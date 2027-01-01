using System.Collections.Concurrent;
using Cupcake.Core.Browsing;
using Cupcake.Core.Browsing.Records;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Cupcake.Core.Tests.Browsing;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Cupcake.Core.Tests.Sync;

public sealed class LiveUpdatesTests : IDisposable
{
    private const string Notifications = "/ws/ccc/notifications/";
    private const string Timers = "/ws/ccrv/timekeepers/";
    private const string Confirmed = """{"type": "subscription.confirmed", "subscription_type": "async_task_updates"}""";
    private readonly SyncHarness harness = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private LiveServer Server => harness.Live;

    public void Dispose() => harness.Dispose();

    [Fact]
    public async Task OneConnectionServesEveryoneAndClosesAfterTheLast()
    {
        var (first, second) = (new ConcurrentQueue<LiveEvent>(), new ConcurrentQueue<LiveEvent>());
        var one = harness.Sync.Live.Subscribe(LiveTopic.Notifications, first.Enqueue);
        var two = harness.Sync.Live.Subscribe(LiveTopic.Notifications, second.Enqueue);
        Assert.Equal("""{"type":"subscribe","subscription_type":"async_task_updates"}""", await Server.ReadAsync(Notifications));
        var (address, origin) = Assert.Single(Server.Connections);
        Assert.Equal(("wss://lab.example.org/ws/ccc/notifications/?token=device%2Btoken", "https://lab.example.org"), (address.AbsoluteUri, origin));

        await Server.SendAsync(Notifications, "not json");
        await Server.SendAsync(Notifications, """{"type": "system.notification", "title": "x"}""");
        await Server.SendAsync(Notifications, Confirmed);
        await LiveServer.UntilAsync(() => !first.IsEmpty && !second.IsEmpty);
        Assert.Equal([new LiveEvent.Connected()], first);

        one.Dispose();
        await Server.SendAsync(Notifications, """{"type": "async_task.update", "task_id": "t1", "status": "STARTED", "progress_percentage": 12.5, "error_message": ""}""");
        await LiveServer.UntilAsync(() => second.Count == 2);
        Assert.Equal(new LiveEvent.TaskChanged("t1", "STARTED") { Progress = 12.5, Error = "" }, second.Last());
        Assert.Single(first);
        two.Dispose();
        await Assert.ThrowsAnyAsync<Exception>(() => Server.ReadAsync(Notifications).WaitAsync(TimeSpan.FromSeconds(5), Cancellation));
        Assert.Single(Server.Connections);
    }

    [Fact]
    public async Task ADroppedOrRefusedConnectionIsMadeAgain()
    {
        var events = new ConcurrentQueue<LiveEvent>();
        using var subscription = harness.Sync.Live.Subscribe(LiveTopic.Timers, events.Enqueue);
        await LiveServer.UntilAsync(() => Server.IsOpen(Timers));
        Server.Refuses = true;
        Server.Drop(Timers);
        await LiveServer.UntilAsync(() => Server.Connections.Count >= 3);
        Server.Refuses = false;
        await Server.SendAsync(Timers, """{"type": "ccrv.connection.established"}""");
        await Server.SendAsync(Timers, """{"type": "timekeeper.started", "timekeeperId": "4", "sessionId": "7", "stepId": null}""");
        await LiveServer.UntilAsync(() => events.Count == 2);
        Assert.Equal([new LiveEvent.Connected(), new LiveEvent.TimerChanged(7)], events);
    }

    [Fact]
    public async Task WorkingOfflineAndStoppingCloseTheConnection()
    {
        using var subscription = harness.Sync.Live.Subscribe(LiveTopic.Timers, _ => { });
        await LiveServer.UntilAsync(() => Server.IsOpen(Timers));
        harness.Client.ForceOffline = true;
        await harness.Sync.StopAsync();
        var connections = Server.Connections.Count;
        harness.Sync.Resume();
        await Task.Delay(50, Cancellation);
        Assert.Equal(connections, Server.Connections.Count);
        harness.Client.ForceOffline = false;
        await LiveServer.UntilAsync(() => Server.Connections.Count == connections + 1);
    }

    [Fact]
    public async Task ATimerChangedElsewhereIsShownInItsSession()
    {
        var protocol = new CachedProtocol { ServerId = 1, ProtocolTitle = "Staining", Enabled = true };
        var section = new CachedProtocolSection { ServerId = 2, ProtocolClientId = protocol.ClientId, Order = 0 };
        var step = new CachedProtocolStep { ServerId = 3, Order = 0, SectionClientId = section.ClientId, StepDescription = "Wait", StepDuration = 60 };
        var session = new CachedSession { ServerId = 7, Enabled = true, Status = "draft", Name = "Run", ProtocolServerIds = [1] };
        await harness.SaveAsync(new InstanceMetadata { CurrentUserId = 3 }, protocol, section, step, session);
        harness.On("GET time-keepers/", SyncHarness.Page(
            """{"id": 4, "session": 7, "step": 3, "started": true, "start_time": "1970-01-01T00:00:00Z", "current_duration": 60, "original_duration": 60}"""));
        var page = RecordPage.For(Source(), new RecordLink.Session(session.ClientId));
        var refreshed = 0;
        harness.Sync.Records.TimersRefreshed += () => refreshed++;
        Assert.False(await page.FollowAsync(new LiveEvent.TimerChanged(8), Cancellation));
        Assert.Empty(harness.Requests);
        Assert.True(await page.FollowAsync(new LiveEvent.TimerChanged(7), Cancellation));
        Assert.Equal(1, refreshed);
        Assert.Equal("GET time-keepers/", Assert.Single(harness.Requests).Route);
        var shown = (await page.LoadAsync([], Cancellation))!.Sections[0].Items.OfType<StepItem>().Single();
        Assert.Contains(shown.Edits, option => option.Label == "Stop Timer");
        var window = RecordPage.For(Source(), shown.Window!);
        Assert.Equal(page.Topics, window.Topics);
        Assert.False(await window.FollowAsync(new LiveEvent.TimerChanged(8), Cancellation));
        Assert.True(await window.FollowAsync(new LiveEvent.TimerChanged(7), Cancellation));
    }

    [Fact]
    public async Task ATranscriptAppearsWhenTheServerHasWrittenIt()
    {
        var session = new CachedSession { ServerId = 7, Enabled = true, Status = "draft", Name = "Run" };
        var note = new CachedSessionAnnotation { ServerId = 5, SessionClientId = session.ClientId, AnnotationText = "", AnnotationType = "audio" };
        await harness.SaveAsync(new InstanceMetadata { CurrentUserId = 3 }, session, note);
        var transcript = "null";
        harness.On("GET session-annotations/", (_, _) => StubHandler.Json(SyncHarness.Page(
            $$"""{"id": 5, "session": 7, "annotation": 41, "annotation_text": "", "annotation_type": "audio", "order": 0, "transcription": {{transcript}}}""")));
        var page = RecordPage.For(Source(), new RecordLink.Session(session.ClientId));
        Assert.False(await page.FollowAsync(new LiveEvent.TranscriptChanged(5, TranscriptState.Started), Cancellation));
        Assert.True(await page.FollowAsync(new LiveEvent.TranscriptChanged(41, TranscriptState.Started), Cancellation));
        Assert.Equal("Transcribing\u2026", Assert.Single((await NoteAsync()).Badges).Text);
        transcript = "\"add the buffer\"";
        Assert.True(await page.FollowAsync(new LiveEvent.TranscriptChanged(41, TranscriptState.Completed), Cancellation));
        Assert.Equal("add the buffer", (await NoteAsync()).Transcript);
        Assert.Empty((await NoteAsync()).Badges);

        async Task<NoteItem> NoteAsync() =>
            Assert.IsType<NoteItem>(Assert.Single((await page.LoadAsync(new DetailChoices { ["view"] = 1 }, Cancellation))!.Sections[0].Items));
    }

    [Fact]
    public async Task AJobNoteShowsThatItIsBeingTranscribed()
    {
        var job = new CachedInstrumentJob { ServerId = 7, JobName = "Digest" };
        var note = new CachedInstrumentJobNote
        {
            ServerId = 5, AnnotationServerId = 41, InstrumentJobClientId = job.ClientId, AnnotationText = "", AnnotationType = "audio",
        };
        await harness.SaveAsync(new InstanceMetadata { CurrentUserId = 3 }, job, note);
        var page = RecordPage.For(Source(), new RecordLink.Job(job.ClientId));
        Assert.False(await page.FollowAsync(new LiveEvent.TranscriptChanged(40, TranscriptState.Started), Cancellation));
        Assert.True(await page.FollowAsync(new LiveEvent.TranscriptChanged(41, TranscriptState.Started), Cancellation));
        var badges = (await page.LoadAsync([], Cancellation))!.Sections.SelectMany(section => section.Items).OfType<NoteItem>().Single().Badges;
        Assert.Contains(badges, badge => badge.Text == "Transcribing\u2026");
        Assert.True(await page.FollowAsync(new LiveEvent.TranscriptChanged(41, TranscriptState.Completed), Cancellation));
        Assert.Contains(harness.Requests, request => request.Route == "GET instrument-job-annotations/");
    }

    private BrowseSource Source() => new(harness.Notebook, harness.Sync, () => false, new FixedClock(DateTimeOffset.UnixEpoch));
}

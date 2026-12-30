using System.Net;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Cupcake.Core.Tests.Sync;

public sealed class RecordRefreshTests : IDisposable
{
    private const string Column =
        """
        "type": "t", "not_applicable": false, "not_available": false, "mandatory": false, "hidden": false, "readonly": false, "staff_only": false
        """;

    private readonly SyncHarness harness = new();
    private readonly CachedSession session = new() { ServerId = 2, Enabled = true, Status = "draft" };

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose() => harness.Dispose();

    [Fact]
    public async Task TimersAreLinkedAndAQueuedActionKeepsTheLocalState()
    {
        var (first, second) = await StepsAsync();
        var unsent = Timer(first, null);
        var running = Timer(second, 12);
        await harness.SaveAsync(unsent, running);
        await harness.SaveAsync(context => context.EnqueueAsync(new TimeKeeperActionPayload(TimeKeeperAction.Start), running.ClientId, Cancellation));
        harness.On("GET time-keepers/", SyncHarness.Page(
            """{"id": 11, "session": 2, "step": 3, "started": true, "start_time": "2027-03-10T12:00:00Z", "current_duration": 40, "original_duration": 60}""",
            """{"id": 12, "session": 2, "step": 4, "started": true, "current_duration": 5, "original_duration": 60}""",
            """{"id": 13, "session": 2, "step": 99, "started": true, "current_duration": 5, "original_duration": 60}"""));

        await harness.Sync.Records.SessionAsync(session.ClientId, includesNotes: false, Cancellation);

        var linked = await harness.RowAsync<CachedTimeKeeper>(unsent.ClientId);
        Assert.Equal((11, true, 40), (linked.ServerId, linked.Started, linked.CurrentDuration));
        Assert.Equal(60, (await harness.RowAsync<CachedTimeKeeper>(running.ClientId)).CurrentDuration);
        Assert.Equal(2, await harness.ReadAsync(context => context.TimeKeepers.CountAsync(Cancellation)));
    }

    [Fact]
    public async Task BookingNotesAreLinkedToTheirBooking()
    {
        var (step, _) = await StepsAsync();
        await harness.SaveAsync(Booking(step, 20), Booking(step, 21), Booking(step, 22));
        harness.On("GET instrument-usage-step-annotations/", (request, _) => request.RequestUri!.Query switch
            {
                "?step_annotation=20" => StubHandler.Json("{}", HttpStatusCode.InternalServerError),
                "?step_annotation=21" => StubHandler.Json(SyncHarness.Page()),
                _ => StubHandler.Json(SyncHarness.Page("""{"id": 1, "step_annotation": 22, "instrument_usage": 8}""")),
            })
            .On("GET instrument-usage/8/", """
                {"id": 8, "instrument": 1, "instrument_name": "Astral", "time_started": "2027-03-10T12:00:00Z", "description": "Run", "approved": true, "maintenance": false}
                """);

        await harness.Sync.Records.SessionAsync(session.ClientId, includesNotes: false, Cancellation);

        Assert.Equal(
            [null, null, 8L],
            await harness.ReadAsync(context => context.StepAnnotations.OrderBy(row => row.ServerId).Select(row => row.InstrumentUsageServerId).ToListAsync(Cancellation)));
        Assert.Equal("Astral", (await harness.ReadAsync(context => context.InstrumentUsages.SingleAsync(Cancellation))).InstrumentName);
    }

    [Fact]
    public async Task LosingTheConnectionStopsTheRefresh()
    {
        var (step, _) = await StepsAsync();
        await harness.SaveAsync(Booking(step, 20));
        harness.On("GET time-keepers/", (_, _) => SyncHarness.NoConnection());

        await harness.Sync.Records.SessionAsync(session.ClientId, includesNotes: false, Cancellation);

        Assert.Single(harness.Requests);
    }

    [Fact]
    public async Task JobNotesFollowTheServerWithoutLosingUnsentWork()
    {
        var job = new CachedInstrumentJob { ServerId = 3, JobName = "Course" };
        var edited = JobNote(job, 6);
        edited.Transcription = "mine";
        var unsent = JobNote(job, null);
        await harness.SaveAsync(job, JobNote(job, 5), unsent);
        await harness.QueueAsync(edited, OutboxOperationType.UpdateInstrumentJobNoteTranscription);
        harness.On("GET instrument-jobs/3/", """{"detail": "Broken."}""", HttpStatusCode.BadGateway)
            .On("GET instrument-job-annotations/", SyncHarness.Page(
                """{"id": 6, "instrument_job": 3, "annotation_text": "x", "annotation_type": "audio", "role": "user", "order": 0, "transcription": "theirs"}""",
                """{"id": 7, "instrument_job": 3, "annotation_text": "new", "annotation_type": "text", "role": "staff", "order": 1}""",
                """{"id": 8, "instrument_job": 3, "annotation_type": "booking", "role": "staff", "order": 2}"""));

        await harness.Sync.Records.JobAsync(job.ClientId, Cancellation);

        var notes = await harness.ReadAsync(context => context.InstrumentJobNotes.ToListAsync(Cancellation));
        Assert.Equal([null, 6, 7], notes.Select(note => note.ServerId).Order());
        Assert.Equal("mine", notes.Single(note => note.ServerId == 6).Transcription);
        Assert.Equal(3, await harness.ReadAsync(context => context.InstrumentJobAnnotations.CountAsync(Cancellation)));
    }

    [Fact]
    public async Task FavouritesAreReplacedOnlyWithinTheirOwner()
    {
        var deleted = Favourite(1, user: 7);
        deleted.PendingDeletion = true;
        await harness.SaveAsync(deleted, Favourite(2, user: 7), Favourite(3, user: null), Favourite(null, user: 7));
        harness.On("GET favourite-options/", SyncHarness.Page(
            """{"id": 1, "name": "organism", "type": "characteristics", "value": "back", "is_global": false}""",
            """{"id": 4, "name": "organism", "type": "characteristics", "value": "yeast", "is_global": false}"""));

        await harness.Sync.Records.FavouritesAsync(new FavouriteOwner.User(7), "organism", Cancellation);

        var rows = await harness.ReadAsync(context => context.FavouriteMetadataOptions.ToListAsync(Cancellation));
        Assert.Equal([null, 1, 3, 4], rows.Select(row => row.ServerId).Order());
        Assert.True(rows.Single(row => row.ServerId == 1).PendingDeletion);
        Assert.Equal(7, rows.Single(row => row.ServerId == 4).UserId);
    }

    [Fact]
    public async Task FoldersThatWereRemovedDisappear()
    {
        await harness.SaveAsync(
            new CachedAnnotationFolder { ServerId = 1, FolderName = "Old", SessionServerId = 2 },
            new CachedFolderAnnotation { ServerId = 9, FolderServerId = 4, AnnotationText = "Old" });
        harness.On("GET session-annotation-folders/", SyncHarness.Page("""{"id": 1, "session": 2, "folder": 4}"""))
            .On("GET annotation-folders/4/", """{"id": 4, "folder_name": "Gels", "can_edit": true, "can_delete": true}""")
            .On("GET annotation-folders/4/children/", """
                {"folders": [{"id": 5, "folder_name": "Inner", "can_edit": true, "can_delete": true}],
                 "annotations": [{"id": 10, "annotation": "Lane 1", "annotation_type": "text", "transcribed": false}]}
                """);

        await harness.Sync.Records.SessionFoldersAsync(2, Cancellation);
        await harness.Sync.Records.FolderAsync(4, Cancellation);

        var folders = await harness.ReadAsync(context => context.AnnotationFolders.OrderBy(row => row.ServerId).ToListAsync(Cancellation));
        Assert.Equal([("Gels", 2L, null), ("Inner", null, 4L)], folders.Select(row => (row.FolderName, row.SessionServerId, row.ParentFolderServerId)));
        Assert.Equal("Lane 1", (await harness.ReadAsync(context => context.FolderAnnotations.SingleAsync(Cancellation))).AnnotationText);
    }

    [Fact]
    public async Task AQueuedCellEditSurvivesATableRefresh()
    {
        await harness.SaveAsync(
            new CachedInstrument
            {
                ServerId = 1, InstrumentName = "Astral", Enabled = true, AcceptsBookings = true, AllowOverlappingBookings = false,
                MaintenanceOverdue = false, MetadataTableServerId = 4,
            },
            new CachedMetadataColumn { ServerId = 5, MetadataTableServerId = 4, Name = "a", Type = "t", Value = "mine" },
            new CachedMetadataColumn { ServerId = 6, MetadataTableServerId = 4, Name = "b", Type = "t", Value = "old" });
        await harness.SaveAsync(context => context.EnqueueColumnValueAsync(new UpdateMetadataColumnValuePayload(5, 4, "mine"), Cancellation));
        harness.On("GET metadata-tables/4/", """
            {"id": 4, "name": "T", "sample_count": 0, "version": "1.0", "is_published": false, "can_edit": true,
             "columns": [{"id": 5, "name": "a", "value": "theirs", COLUMN}, {"id": 6, "name": "b", "value": "new", COLUMN}]}
            """.Replace("COLUMN", Column, StringComparison.Ordinal));

        await harness.Sync.Records.InstrumentAsync(1, Cancellation);

        Assert.Equal(
            ["mine", "new"],
            await harness.ReadAsync(context => context.MetadataColumns.OrderBy(row => row.ServerId).Select(row => row.Value).ToListAsync(Cancellation)));
    }

    [Fact]
    public async Task ANoteFileIsDownloadedOnceAndStaysAvailable()
    {
        var note = new CachedSessionAnnotation { ServerId = 6, SessionClientId = session.ClientId, AnnotationText = "", AnnotationType = "image" };
        await harness.SaveAsync(session, note);
        harness.On("GET session-annotations/6/", """
                {"id": 6, "session": 2, "annotation": 1, "annotation_text": "", "annotation_type": "image", "order": 0, "file_url": "https://lab.example.org/api/v1/files/gel.PNG?token=x"}
                """)
            .On("GET files/gel.PNG", (_, _) => new HttpResponseMessage { Content = new ByteArrayContent([]) });
        await Assert.ThrowsAsync<SyncException>(() => harness.Sync.Records.NoteFileAsync(NoteKind.Session, note.ClientId, Cancellation));
        harness.On("GET files/gel.PNG", (_, _) => new HttpResponseMessage { Content = new ByteArrayContent([1, 2, 3]) });

        var file = await harness.Sync.Records.NoteFileAsync(NoteKind.Session, note.ClientId, Cancellation);
        Assert.EndsWith("session-6.png", file, StringComparison.Ordinal);
        Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(file, Cancellation));
        harness.Requests.Clear();
        Assert.Equal(file, await harness.Sync.Records.NoteFileAsync(NoteKind.Session, note.ClientId, Cancellation));
        Assert.Empty(harness.Requests);
    }

    [Fact]
    public async Task AFileThatHasNotBeenSentIsReadFromThisComputer()
    {
        var note = new CachedSessionAnnotation { SessionClientId = session.ClientId, AnnotationText = "", AnnotationType = "image", PendingFileName = "a.jpg" };
        await harness.SaveAsync(session, note);

        await Assert.ThrowsAsync<SyncException>(() => harness.Sync.Records.NoteFileAsync(NoteKind.Session, note.ClientId, Cancellation));
        Directory.CreateDirectory(harness.Notebook.Paths.AttachmentsDirectory);
        await File.WriteAllTextAsync(Path.Combine(harness.Notebook.Paths.AttachmentsDirectory, "a.jpg"), "x", Cancellation);
        Assert.EndsWith("a.jpg", await harness.Sync.Records.NoteFileAsync(NoteKind.Session, note.ClientId, Cancellation), StringComparison.Ordinal);
        Assert.Empty(harness.Requests);
    }

    [Fact]
    public async Task StoppingWaitsForARunningRefresh()
    {
        await harness.SaveAsync(session);
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        harness.On("GET time-keepers/", (_, _) =>
        {
            started.Set();
            release.Wait(Cancellation);
            return StubHandler.Json(SyncHarness.Page());
        });
        var refresh = harness.Sync.Records.SessionAsync(session.ClientId, includesNotes: false, Cancellation);
        started.Wait(Cancellation);

        var stopping = harness.Sync.StopAsync();
        Assert.False(stopping.IsCompleted);
        release.Set();
        await stopping;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => refresh);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => harness.Sync.Records.SessionAsync(session.ClientId, includesNotes: false, Cancellation));
        harness.Sync.Resume();
        await harness.Sync.Records.SessionAsync(session.ClientId, includesNotes: false, Cancellation);
    }

    private static CachedInstrumentJobNote JobNote(CachedInstrumentJob job, long? serverId) => new()
    {
        ServerId = serverId, InstrumentJobClientId = job.ClientId, AnnotationText = "note", AnnotationType = "audio",
    };

    private static CachedFavouriteMetadataOption Favourite(long? serverId, long? user) => new()
    {
        ServerId = serverId, Name = "organism", Type = "characteristics", Value = "old", UserId = user, IsGlobal = user is null,
    };

    private CachedTimeKeeper Timer(CachedProtocolStep step, long? serverId) => new()
    {
        ServerId = serverId, SessionClientId = session.ClientId, StepClientId = step.ClientId, CurrentDuration = 60, OriginalDuration = 60,
    };

    private CachedStepAnnotation Booking(CachedProtocolStep step, long serverId) => new()
    {
        ServerId = serverId, SessionClientId = session.ClientId, StepClientId = step.ClientId, AnnotationText = "", AnnotationType = "booking",
    };

    private async Task<(CachedProtocolStep First, CachedProtocolStep Second)> StepsAsync()
    {
        var first = new CachedProtocolStep { ServerId = 3, StepDescription = "", Order = 0 };
        var second = new CachedProtocolStep { ServerId = 4, StepDescription = "", Order = 1 };
        await harness.SaveAsync(session, first, second);
        return (first, second);
    }
}

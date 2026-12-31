using System.Net;
using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Cupcake.Core.Networking;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Cupcake.Core.Tests.Browsing;
using Cupcake.Core.Tests.Sync;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Cupcake.Core.Tests.Editing;

public sealed class SessionEditTests : IDisposable
{
    private const string SavedSession =
        """{"id": 2, "unique_id": "u", "name": "Renamed", "enabled": false, "protocols": [1], "projects": [5], "owner": 1, "owner_username": "ada", "editors": [3], "editors_usernames": ["bob"], "viewers": [], "viewers_usernames": []}""";

    private static readonly DateTimeOffset Now = new(2027, 3, 10, 12, 0, 0, TimeSpan.Zero);
    private readonly SyncHarness harness = new();
    private readonly CachedProtocol protocol = new() { ProtocolTitle = "Lysis", Enabled = true, ServerId = 1 };
    private readonly CachedProtocolStep step;
    private readonly CachedSession session;

    public SessionEditTests()
    {
        var section = new CachedProtocolSection { Order = 0, SectionDescription = "Setup", ProtocolClientId = protocol.ClientId };
        step = new CachedProtocolStep { ServerId = 3, Order = 0, StepDescription = "Spin", StepDuration = 60, SectionClientId = section.ClientId };
        protocol.Sections.Add(section);
        section.Steps.Add(step);
        session = new CachedSession
        {
            ServerId = 2, Name = "Run 7", Enabled = true, Status = "running", ProtocolServerIds = [1], ProtocolClientIds = [protocol.ClientId],
        };
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose() => harness.Dispose();

    [Fact]
    public async Task ANewSessionIsSavedAndQueued()
    {
        await harness.SaveAsync(protocol, new CachedProject { ServerId = 5, ProjectName = "Kinases" });

        var form = await OpenAsync(new RecordEdit.NewSession(protocol.ClientId));
        var values = form.CreateValues();
        Assert.StartsWith("Lysis, ", values.Text("name"), StringComparison.Ordinal);
        values["projects"] = new RowList<string>(["5"]);
        var opened = Assert.IsType<RecordLink.Session>((await form.SubmitAsync(values, Cancellation)).Opens);

        var row = await harness.RowAsync<CachedSession>(opened.ClientId);
        Assert.Equal(("running", true, true), (row.Status, row.IsRunning, row.Enabled));
        Assert.Equal([protocol.ClientId], row.ProtocolClientIds);
        Assert.Equal([5L], row.ProjectServerIds!);
        Assert.Equal(OutboxOperationType.CreateSession, Assert.Single(await harness.EntriesAsync()).OperationType);
    }

    [Fact]
    public async Task AFormSaysWhatIsMissing()
    {
        var form = await OpenAsync(new RecordEdit.NewSession());
        var values = form.CreateValues();
        values["name"] = "  ";
        Assert.Equal("Session name is needed.", form.ProblemWith(values));
        await Assert.ThrowsAsync<InvalidOperationException>(() => form.SubmitAsync(values, Cancellation));
        values["name"] = "Run 8";
        Assert.Null(form.ProblemWith(values));
    }

    [Fact]
    public async Task EditingASessionOnTheServerSendsProjectsOnlyWhenTheyChange()
    {
        session.ProjectServerIds = [5];
        await harness.SaveAsync(protocol, session);
        harness.On("PATCH sessions/2/", SavedSession);

        var form = await OpenAsync(new RecordEdit.EditSession(session.ClientId));
        var values = form.CreateValues();
        values["name"] = "Renamed";
        await form.SubmitAsync(values, Cancellation);
        values["projects"] = new RowList<string>([]);
        await form.SubmitAsync(values, Cancellation);

        Assert.DoesNotContain("projects", harness.Requests[0].Body, StringComparison.Ordinal);
        Assert.Contains("\"projects\":[]", harness.Requests[1].Body, StringComparison.Ordinal);
        Assert.Equal("Renamed", (await harness.RowAsync<CachedSession>(session.ClientId)).Name);
    }

    [Fact]
    public async Task ASessionTheServerRefusesToChangeStaysAsItWas()
    {
        await harness.SaveAsync(protocol, session);
        harness.On("PATCH sessions/2/", """{"detail": "Not yours."}""", HttpStatusCode.Forbidden);
        harness.On("DELETE sessions/2/", (_, _) => SyncHarness.NoConnection());
        var form = await OpenAsync(new RecordEdit.EditSession(session.ClientId));
        var values = form.CreateValues();
        values["name"] = "Renamed";

        var refused = await Assert.ThrowsAsync<ApiHttpException>(() => form.SubmitAsync(values, Cancellation));
        Assert.Equal("Not yours.", refused.UserFacingMessage);
        await Assert.ThrowsAsync<ApiTransportException>(() => RunAsync(new RecordEdit.DeleteSession(session.ClientId)));
        Assert.Equal("Run 7", (await harness.RowAsync<CachedSession>(session.ClientId)).Name);
    }

    [Fact]
    public async Task DeletingASessionRemovesEverythingRecordedInIt()
    {
        await harness.SaveAsync(protocol, session);
        var photo = Path.Combine(harness.Notebook.Paths.Directory, "gel.png");
        await File.WriteAllTextAsync(photo, "x", Cancellation);
        await RunAsync(new RecordEdit.AddNote(session.ClientId, step.ClientId, NoteInput.Photo), ("body", photo));
        await RunAsync(new RecordEdit.AddNote(session.ClientId, null, NoteInput.Text), ("body", "Gel"));
        await RunAsync(new RecordEdit.ChangeTimer(session.ClientId, step.ClientId, TimeKeeperAction.Start));
        await RunAsync(new RecordEdit.MarkDone(session.ClientId, step.ClientId, step.ClientId, true));
        await harness.SaveAsync(
            new CachedAnnotationFolder { ServerId = 20, FolderName = "Gels", SessionServerId = 2 },
            new CachedAnnotationFolder { ServerId = 21, FolderName = "Raw", ParentFolderServerId = 20 },
            new CachedAnnotationFolder { ServerId = 22, FolderName = "Scans", ParentFolderServerId = 21 },
            new CachedAnnotationFolder { ServerId = 30, FolderName = "Other", SessionServerId = 9 },
            new CachedFolderAnnotation { ServerId = 40, FolderServerId = 22, AnnotationText = "Lane 1" },
            new CachedFolderAnnotation { ServerId = 41, FolderServerId = 30, AnnotationText = "Lane 2" },
            new CachedStepVariation { ServerId = 50, StepServerId = 3, SessionServerId = 2, VariationDescription = "Longer", VariationDuration = 90 },
            new CachedStepVariation { ServerId = 51, StepServerId = 3, SessionServerId = 9, VariationDescription = "Shorter", VariationDuration = 30 });
        var kept = Assert.Single(Directory.GetFiles(harness.Notebook.Paths.AttachmentsDirectory));
        harness.On("DELETE sessions/2/", "", HttpStatusCode.NoContent);

        Assert.True((await RunAsync(new RecordEdit.DeleteSession(session.ClientId))).ClosesRecord);

        Assert.False(File.Exists(kept));
        Assert.Empty(await harness.EntriesAsync());
        Assert.Equal(0, await harness.ReadAsync(async context =>
            await context.Sessions.CountAsync(Cancellation) + await context.StepAnnotations.CountAsync(Cancellation)
            + await context.SessionAnnotations.CountAsync(Cancellation) + await context.TimeKeepers.CountAsync(Cancellation)
            + await context.CompletedItems.CountAsync(Cancellation)));
        Assert.Equal((30, 41, 51), await harness.ReadAsync(async context => (
            (await context.AnnotationFolders.SingleAsync(Cancellation)).ServerId,
            (await context.FolderAnnotations.SingleAsync(Cancellation)).ServerId,
            (await context.StepVariations.SingleAsync(Cancellation)).ServerId)));
    }

    [Fact]
    public async Task ASessionDeletedWhileItIsBeingSentIsDeletedOnTheServerToo()
    {
        await harness.SaveAsync(protocol);
        var opened = Assert.IsType<RecordLink.Session>((await RunAsync(new RecordEdit.NewSession(protocol.ClientId))).Opens);
        var sending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var answer = new ManualResetEventSlim();
        harness.On("POST sessions/", (_, _) =>
        {
            sending.SetResult();
            answer.Wait(Cancellation);
            return StubHandler.Json(SavedSession);
        });
        harness.On("DELETE sessions/2/", "", HttpStatusCode.NoContent);
        var sync = Task.Run(() => harness.Sync.SyncAllAsync(), Cancellation);
        await sending.Task.WaitAsync(Cancellation);
        var deletion = Task.Run(() => RunAsync(new RecordEdit.DeleteSession(opened.ClientId)), Cancellation);
        await Task.WhenAny(deletion, Task.Delay(300, Cancellation));
        answer.Set();
        await Task.WhenAll(sync, deletion);
        Assert.Contains(harness.Requests.ToList(), request => request.Route == "DELETE sessions/2/");
        Assert.Equal(0, await harness.ReadAsync(context => context.Sessions.CountAsync(Cancellation)));
        Assert.Empty(await harness.EntriesAsync());
    }

    [Theory]
    [InlineData(NoteInput.Text, true, "text", OutboxOperationType.CreateTextAnnotation)]
    [InlineData(NoteInput.Text, false, "text", OutboxOperationType.CreateSessionTextAnnotation)]
    [InlineData(NoteInput.Calculator, true, "calculator", OutboxOperationType.CreateTextAnnotation)]
    [InlineData(NoteInput.Sketch, true, "sketch", OutboxOperationType.CreateStepSketchAnnotation)]
    [InlineData(NoteInput.Sketch, false, "sketch", OutboxOperationType.CreateSessionSketchAnnotation)]
    public async Task ANoteIsSavedAndQueuedForItsKind(NoteInput input, bool onStep, string type, OutboxOperationType operation)
    {
        await harness.SaveAsync(protocol, session);
        await RunAsync(new RecordEdit.AddNote(session.ClientId, onStep ? step.ClientId : null, input), ("body", "[1]"));

        var entry = Assert.Single(await harness.EntriesAsync());
        Assert.Equal(operation, entry.OperationType);
        IAnnotation note = onStep
            ? await harness.RowAsync<CachedStepAnnotation>(entry.RelatedClientId)
            : await harness.RowAsync<CachedSessionAnnotation>(entry.RelatedClientId);
        Assert.Equal(type, note.AnnotationType);
        Assert.Equal(input == NoteInput.Sketch ? $"{note.ClientId}.json" : null, note.PendingFileName);
    }

    [Fact]
    public async Task ARunningTimerIsNamedAfterItsStepAndReagents()
    {
        var taq = new CachedReagent { ServerId = 6, Name = "Taq", Unit = "uL" };
        step.StepDescription = "<p>Add %8.quantity% uL %8.name%</p>";
        await harness.SaveAsync(
            protocol, session, taq,
            new CachedStepReagent { ServerId = 8, StepClientId = step.ClientId, ReagentClientId = taq.ClientId, Quantity = 2 });
        await RunAsync(new RecordEdit.ChangeTimer(session.ClientId, step.ClientId, TimeKeeperAction.Start));

        var timer = Assert.Single(await RunningTimers.ListAsync(SourceAt(new FixedClock(Now)), Cancellation));
        Assert.Equal(("Run 7: Add 2 uL Taq", Now.AddMinutes(1)), (timer.Label, timer.FinishesAt));
        await RunAsync(new RecordEdit.ChangeTimer(session.ClientId, step.ClientId, TimeKeeperAction.Stop));
        Assert.Empty(await RunningTimers.ListAsync(SourceAt(new FixedClock(Now)), Cancellation));
    }

    [Fact]
    public void ProblemsAreDescribedWithoutTechnicalDetails()
    {
        Assert.Equal("No room.", Problems.Describe(new SyncException("No room.")));
        Assert.Equal("This hasn't reached the server yet. Sync, then try again.", Problems.Describe(new ParentNotSyncedException()));
        Assert.Equal("Cupcake couldn't save this on this computer.", Problems.Describe(new IOException("0x80070020")));
    }

    [Fact]
    public async Task AFileThatCannotBeCopiedLeavesNoNote()
    {
        await harness.SaveAsync(protocol, session);
        await Assert.ThrowsAsync<SyncException>(() => RunAsync(
            new RecordEdit.AddNote(session.ClientId, step.ClientId, NoteInput.Photo),
            ("body", Path.Combine(harness.Notebook.Paths.Directory, "missing.png"))));
        Assert.Empty(await harness.EntriesAsync());
        Assert.Equal(0, await harness.ReadAsync(context => context.StepAnnotations.CountAsync(Cancellation)));
    }

    [Fact]
    public async Task CrossingOutWaitsForTheServerWhenTheNoteIsThere()
    {
        var sent = Note(serverId: 9);
        await harness.SaveAsync(protocol, session, sent);
        harness.On("PATCH step-annotations/9/", """{"detail": "No."}""", HttpStatusCode.Forbidden);
        await Assert.ThrowsAsync<ApiHttpException>(() => RunAsync(new RecordEdit.CrossOutNote(NoteKind.Step, sent.ClientId, true)));
        Assert.False((await harness.RowAsync<CachedStepAnnotation>(sent.ClientId)).Scratched);

        harness.On("PATCH step-annotations/9/", "{}");
        await RunAsync(new RecordEdit.CrossOutNote(NoteKind.Step, sent.ClientId, true));
        Assert.True((await harness.RowAsync<CachedStepAnnotation>(sent.ClientId)).Scratched);
        Assert.Equal("""{"scratched":true}""", harness.Requests[^1].Body);
    }

    [Fact]
    public async Task ANoteCrossedOutBeforeItIsSentArrivesCrossedOut()
    {
        var note = Note(serverId: null);
        note.Scratched = true;
        await harness.SaveAsync(protocol, session);
        await harness.QueueAsync(note, OutboxOperationType.CreateTextAnnotation);
        harness.On(
            "POST step-annotations/",
            """{"id": 9, "session": 2, "step": 3, "annotation": 4, "annotation_text": "Cloudy", "annotation_type": "text", "order": 0, "scratched": false, "created_at": "2027-03-10T12:00:00Z", "updated_at": "2027-03-10T12:00:00Z"}""",
            HttpStatusCode.Created);
        harness.On("PATCH step-annotations/9/", "{}");

        await harness.Sync.ReplayOutboxAsync();

        Assert.Empty(await harness.EntriesAsync());
        Assert.Equal(["POST step-annotations/", "PATCH step-annotations/9/"], harness.Requests.Select(request => request.Route));
        var row = await harness.RowAsync<CachedStepAnnotation>(note.ClientId);
        Assert.Equal((9L, true), (row.ServerId, row.Scratched));
    }

    [Fact]
    public async Task ANoteThatWasNeverSentIsDeletedHere()
    {
        await harness.SaveAsync(protocol, session);
        var note = Note(serverId: null);
        await harness.QueueAsync(note, OutboxOperationType.CreateTextAnnotation);
        await RunAsync(new RecordEdit.DeleteNote(NoteKind.Step, note.ClientId));
        Assert.Empty(harness.Requests);
        Assert.Empty(await harness.EntriesAsync());
        Assert.Equal(0, await harness.ReadAsync(context => context.StepAnnotations.CountAsync(Cancellation)));
    }

    [Fact]
    public async Task ATimerRunsStopsAndResets()
    {
        await harness.SaveAsync(protocol, session);
        var clock = new MovableClock(Now);
        await RunAsync(clock, TimeKeeperAction.Start);
        clock.Now = Now.AddSeconds(20);
        await RunAsync(clock, TimeKeeperAction.Start);
        await RunAsync(clock, TimeKeeperAction.Stop);
        Assert.Equal((false, 40, 60), await TimerAsync());
        await RunAsync(clock, TimeKeeperAction.Reset);
        Assert.Equal((false, 60, 60), await TimerAsync());

        var entries = await harness.EntriesAsync();
        Assert.All(entries, entry => Assert.Equal(OutboxOperationType.SyncTimeKeeperAction, entry.OperationType));
        Assert.Equal(3, entries.Count);
        Assert.Equal(step.ClientId, (await harness.RowAsync<CachedSession>(session.ClientId)).LastViewedStepClientId);

        async Task<(bool, int, int)> TimerAsync()
        {
            var row = await harness.ReadAsync(context => context.TimeKeepers.SingleAsync(Cancellation));
            return (row.Started, row.CurrentDuration, row.OriginalDuration);
        }
    }

    [Fact]
    public async Task ABookingIsMadeThenLinkedToItsStep()
    {
        await harness.SaveAsync(
            protocol,
            session,
            new CachedInstrument
            {
                ServerId = 6, InstrumentName = "Astral", Enabled = true, AcceptsBookings = true, AllowOverlappingBookings = false, MaintenanceOverdue = false,
            });
        harness.On(
            "POST instrument-usage/",
            """{"id": 8, "instrument": 6, "instrument_name": "Astral", "time_started": "2027-03-10T13:00:00Z", "time_ended": "2027-03-10T15:00:00Z", "description": "", "approved": true, "maintenance": false}""");
        harness.On(
            "POST step-annotations/",
            """{"id": 9, "session": 2, "step": 3, "annotation": 4, "annotation_text": "Instrument booking: Astral", "annotation_type": "booking", "order": 0, "scratched": false, "created_at": "2027-03-10T12:00:00Z", "updated_at": "2027-03-10T12:00:00Z"}""");
        harness.On("POST instrument-usage-step-annotations/", """{"id": 1, "step_annotation": 9, "instrument_usage": 8}""");

        var form = await OpenAsync(new RecordEdit.AddNote(session.ClientId, step.ClientId, NoteInput.Booking));
        var values = form.CreateValues();
        Assert.Equal("Instrument is needed.", form.ProblemWith(values));
        values["instrument"] = "6";
        values["end"] = Now;
        Assert.Equal("The end time must be after the start time.", form.ProblemWith(values));
        values["end"] = Now.AddHours(3);
        await form.SubmitAsync(values, Cancellation);

        Assert.Equal(3, harness.Requests.Count);
        Assert.Equal(8, (await harness.ReadAsync(context => context.StepAnnotations.SingleAsync(Cancellation))).InstrumentUsageServerId);
    }

    [Fact]
    public async Task VariationsAreAddedAndDeletedOnTheServer()
    {
        await harness.SaveAsync(protocol, session);
        harness.On(
            "POST step-variations/",
            """{"id": 4, "step": 3, "session": 2, "variation_description": "On ice", "variation_duration": 120}""");
        await RunAsync(new RecordEdit.AddVariation(session.ClientId, step.ClientId), ("description", "On ice"), ("duration", 120));
        var line = Assert.Single((await StepAsync()).Variations);
        Assert.Equal("Variation: On ice (2m)", line.Text);
        harness.On("DELETE step-variations/4/", "", HttpStatusCode.NoContent);
        await RunAsync(line.Edit!.Edit);
        Assert.Empty((await StepAsync()).Variations);
    }

    [Fact]
    public async Task FoldersAreMadeAndDeletedOnTheServer()
    {
        await harness.SaveAsync(
            session,
            new CachedAnnotationFolder { ServerId = 10, FolderName = "Gels", SessionServerId = 2 },
            new CachedAnnotationFolder { ServerId = 11, FolderName = "Inner", ParentFolderServerId = 10 },
            new CachedFolderAnnotation { ServerId = 12, FolderServerId = 11, AnnotationText = "Lane 1", AnnotationType = "text" });
        harness.On("POST annotation-folders/", Folder(13, "Blots"));
        harness.On("POST session-annotation-folders/", """{"id": 1, "session": 2, "folder": 13, "folder_name": "Blots"}""");
        await RunAsync(new RecordEdit.NewFolder(2, null), ("name", "Blots"));
        Assert.Equal(2, (await FolderAsync(13))!.SessionServerId);

        harness.On("DELETE annotation-folders/10/", "", HttpStatusCode.NoContent);
        await RunAsync(new RecordEdit.DeleteFolder(10));
        Assert.Null(await FolderAsync(10));
        Assert.Null(await FolderAsync(11));
        Assert.Equal(0, await harness.ReadAsync(context => context.FolderAnnotations.CountAsync(Cancellation)));

        Task<CachedAnnotationFolder?> FolderAsync(long id) =>
            harness.ReadAsync(context => context.AnnotationFolders.FirstOrDefaultAsync(row => row.ServerId == id, Cancellation));
    }

    [Theory]
    [InlineData(10, "11", "{\"parent_folder\":11}", "DELETE session-annotation-folders/1/")]
    [InlineData(12, "top", "{\"parent_folder\":null}", "POST session-annotation-folders/")]
    public async Task AMovedFolderIsListedOnlyWhereItNowIs(long moved, string target, string sent, string link)
    {
        await harness.SaveAsync(session);
        harness.On(
            "GET session-annotation-folders/",
            SyncHarness.Page("""{"id": 1, "session": 2, "folder": 10}""", """{"id": 2, "session": 2, "folder": 11}"""));
        harness.On("GET annotation-folders/10/", Folder(10, "Gels")).On("GET annotation-folders/11/", Folder(11, "Blots"));
        foreach (var (id, child) in new[] { (10, Folder(12, "Inner")), (11, ""), (12, "") })
        {
            harness.On($"GET annotation-folders/{id}/children/", $$"""{"folders": [{{child}}], "annotations": []}""");
        }

        harness.On($"PATCH annotation-folders/{moved}/", Folder(moved, "Moved"));
        harness.On("DELETE session-annotation-folders/1/", "", HttpStatusCode.NoContent);
        harness.On("POST session-annotation-folders/", """{"id": 3, "session": 2, "folder": 12}""");

        var form = await OpenAsync(new RecordEdit.MoveFolder(moved, 2));
        var places = Assert.IsType<ChoiceField>(Assert.Single(form.Fields)).Options.Select(option => option.Label);
        Assert.Equal(moved == 10 ? ["Session", "Blots"] : ["Session", "Blots", "Gels"], places);
        var values = form.CreateValues();
        values["destination"] = target;
        await form.SubmitAsync(values, Cancellation);

        var changes = harness.Requests.Where(request => !request.Route.StartsWith("GET", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, changes.Count);
        Assert.Contains(changes, request => request.Route == link);
        Assert.Contains(changes, request => request.Route == $"PATCH annotation-folders/{moved}/" && request.Body == sent);
    }

    [Fact]
    public async Task TheOwnerChoosesWhoCanOpenASession()
    {
        await harness.SaveAsync(protocol, session);
        harness.On("GET sessions/2/", SavedSession);
        harness.On("PATCH sessions/2/", SavedSession);
        harness.On("GET users/", SyncHarness.Page("""{"id": 7, "username": "cy"}"""));

        var form = await OpenAsync(new RecordEdit.ManageAccess(new RecordLink.Session(session.ClientId)));
        Assert.Equal("Owner: ada", form.Destination);
        var editors = Assert.IsType<PeopleField>(form.Fields[0]);
        Assert.Equal([new FormOption("3", "bob")], editors.People);
        Assert.Equal([new FormOption("7", "cy")], await editors.Search("c", Cancellation));
        var values = form.CreateValues();
        values["viewers"] = new RowList<string>(["3"]);
        Assert.NotNull(form.ProblemWith(values));
        values["editors"] = new RowList<string>([]);
        await form.SubmitAsync(values, Cancellation);
        Assert.Equal("""{"editors":[],"viewers":[3]}""", harness.Requests[^1].Body);
    }

    [Fact]
    public async Task AnOfflineNotebookKeepsEveryChangeToItself()
    {
        session.ServerId = null;
        await harness.SaveAsync(protocol, session);
        var offline = new BrowseSource(harness.Notebook, null, () => false, new FixedClock(Now));
        await RunAsync(offline, new RecordEdit.AddNote(session.ClientId, step.ClientId, NoteInput.Text), ("body", "Cloudy"));
        await RunAsync(offline, new RecordEdit.ChangeTimer(session.ClientId, step.ClientId, TimeKeeperAction.Start));
        await RunAsync(offline, new RecordEdit.MarkDone(session.ClientId, step.ClientId, step.ClientId, true));
        await RunAsync(offline, new RecordEdit.EditSession(session.ClientId), ("name", "Run 8"));

        Assert.Empty(harness.Requests);
        Assert.Empty(await harness.EntriesAsync());
        var page = await RecordPage.For(offline, new RecordLink.Session(session.ClientId)).LoadAsync([], Cancellation);
        Assert.Equal("Run 8", page!.Title);
        var shown = Assert.IsType<StepItem>(page.Sections[0].Items[0]);
        Assert.True(shown.IsDone && shown.IsLastViewed && shown.Timer!.IsRunning);
        Assert.DoesNotContain(shown.Edits, option => option.Edit is RecordEdit.AddVariation or RecordEdit.AddNote { Input: NoteInput.Booking });
        var note = Assert.IsType<NoteItem>(page.Sections[0].Items[1]);
        await RunAsync(offline, note.Edits.Single(option => option.Label == "Cross Out").Edit);
        await RunAsync(offline, note.Edits.Single(option => option.IsDestructive).Edit);
        Assert.Equal(0, await harness.ReadAsync(context => context.StepAnnotations.CountAsync(Cancellation)));
        await Assert.ThrowsAsync<SyncException>(() => RunAsync(offline, new RecordEdit.DeleteFolder(1)));
    }

    private static string Folder(long id, string name) =>
        $$"""{"id": {{id}}, "folder_name": "{{name}}", "child_folders_count": 0, "annotations_count": 0, "can_edit": true, "can_delete": true}""";

    private static async Task<EditResult> RunAsync(BrowseSource source, RecordEdit edit, params (string Key, object? Value)[] entries)
    {
        var form = await new RecordEditor(source).OpenAsync(edit, Cancellation);
        var values = form.CreateValues();
        foreach (var (key, value) in entries)
        {
            values[key] = value;
        }

        return await form.SubmitAsync(values, Cancellation);
    }

    private BrowseSource SourceAt(TimeProvider clock) => new(harness.Notebook, harness.Sync, () => false, clock);

    private Task<EditForm> OpenAsync(RecordEdit edit) => new RecordEditor(SourceAt(new FixedClock(Now))).OpenAsync(edit, Cancellation);

    private Task<EditResult> RunAsync(RecordEdit edit, params (string Key, object? Value)[] entries) =>
        RunAsync(SourceAt(new FixedClock(Now)), edit, entries);

    private Task<EditResult> RunAsync(TimeProvider clock, TimeKeeperAction action) =>
        RunAsync(SourceAt(clock), new RecordEdit.ChangeTimer(session.ClientId, step.ClientId, action));

    private async Task<StepItem> StepAsync()
    {
        var page = await RecordPage.For(SourceAt(new FixedClock(Now)), new RecordLink.Session(session.ClientId)).LoadAsync([], Cancellation);
        return Assert.IsType<StepItem>(page!.Sections[0].Items[0]);
    }

    private CachedStepAnnotation Note(long? serverId) => new()
    {
        ServerId = serverId, SessionClientId = session.ClientId, StepClientId = step.ClientId, AnnotationText = "Cloudy", AnnotationType = "text",
        CreatedAt = "2027-03-10T11:00:00Z",
    };

    private sealed class MovableClock(DateTimeOffset start) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = start;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}

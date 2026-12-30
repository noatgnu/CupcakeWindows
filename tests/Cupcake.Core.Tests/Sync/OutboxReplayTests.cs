using System.Net;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Cupcake.Core.Tests.Sync;

public sealed class OutboxReplayTests : IDisposable
{
    private const string SavedProtocol = """{"id": 77, "protocol_title": "Lysis", "enabled": true, "sections": []}""";
    private const string SavedStoredReagent =
        """{"id": 9, "reagent": 4, "storage_object": 1, "quantity": 10, "current_quantity": 8, "notes": "server"}""";

    private readonly SyncHarness harness = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose() => harness.Dispose();

    [Fact]
    public async Task AChangeKeepsItsIdempotencyKeyUntilItIsSent()
    {
        var protocol = Protocol();
        var entry = await harness.QueueAsync(protocol, OutboxOperationType.CreateProtocol);
        harness.On("POST protocols/", (_, _) => SyncHarness.NoConnection());
        await harness.Sync.ReplayOutboxAsync();
        await harness.Sync.ReplayOutboxAsync();
        var waiting = Assert.Single(await harness.EntriesAsync());
        Assert.Equal((OutboxEntryStatus.Pending, 2), (waiting.Status, waiting.RetryCount));
        Assert.NotNull(waiting.LastError);

        harness.On("POST protocols/", SavedProtocol, HttpStatusCode.Created);
        await harness.Sync.ReplayOutboxAsync();

        Assert.Empty(await harness.EntriesAsync());
        Assert.Equal(77, (await harness.RowAsync<CachedProtocol>(protocol.ClientId)).ServerId);
        Assert.Equal(3, harness.Requests.Count);
        Assert.All(harness.Requests, request => Assert.Equal(entry.Id.ToString(), request.IdempotencyKey));
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "{}", OutboxEntryStatus.Rejected, OutboxMessages.Unavailable)]
    [InlineData(HttpStatusCode.NotFound, "{}", OutboxEntryStatus.Rejected, OutboxMessages.Unavailable)]
    [InlineData(HttpStatusCode.Gone, "{}", OutboxEntryStatus.Rejected, OutboxMessages.Unavailable)]
    [InlineData(HttpStatusCode.BadRequest, """{"protocol_title": ["Too long."]}""", OutboxEntryStatus.Rejected, "protocol_title: Too long.")]
    [InlineData(HttpStatusCode.UnprocessableEntity, """{"detail": "No."}""", OutboxEntryStatus.Rejected, "No.")]
    [InlineData(HttpStatusCode.Conflict, """{"detail": "Changed."}""", OutboxEntryStatus.Failed, "Changed.")]
    [InlineData(HttpStatusCode.Unauthorized, """{"detail": "Sign in."}""", OutboxEntryStatus.Failed, "Sign in.")]
    [InlineData(HttpStatusCode.InternalServerError, """{"detail": "Broken."}""", OutboxEntryStatus.Failed, "Broken.")]
    [InlineData(
        HttpStatusCode.Conflict,
        """{"detail": "A request with this Idempotency-Key is still being processed."}""",
        OutboxEntryStatus.Pending,
        OutboxMessages.StillProcessing)]
    public async Task TheServersAnswerDecidesWhetherAChangeIsRetried(
        HttpStatusCode answer, string body, OutboxEntryStatus status, string message)
    {
        await harness.QueueAsync(Protocol(), OutboxOperationType.CreateProtocol);
        harness.On("POST protocols/", body, answer);

        await harness.Sync.ReplayOutboxAsync();

        var entry = Assert.Single(await harness.EntriesAsync());
        Assert.Equal(status, entry.Status);
        Assert.Equal(message, entry.LastError);
        await harness.Sync.ReplayOutboxAsync();
        Assert.Equal(status == OutboxEntryStatus.Rejected ? 1 : 2, harness.Requests.Count);
    }

    [Fact]
    public async Task ARejectedParentRejectsItsChildrenUntilItIsRetried()
    {
        var protocol = Protocol();
        var section = new CachedProtocolSection { Order = 0, ProtocolClientId = protocol.ClientId };
        var step = new CachedProtocolStep { Order = 0, StepDescription = "Mix", SectionClientId = section.ClientId };
        var parent = await harness.QueueAsync(protocol, OutboxOperationType.CreateProtocol);
        await harness.QueueAsync(section, OutboxOperationType.CreateSection);
        await harness.QueueAsync(step, OutboxOperationType.CreateStep);
        await harness.QueueAsync(
            new CachedSession { Enabled = true, Status = "draft", ProtocolClientIds = [protocol.ClientId] }, OutboxOperationType.CreateSession);
        harness.On("POST protocols/", """{"detail": "No."}""", HttpStatusCode.BadRequest);

        await harness.Sync.ReplayOutboxAsync();

        var entries = await harness.EntriesAsync();
        Assert.All(entries, entry => Assert.Equal(OutboxEntryStatus.Rejected, entry.Status));
        Assert.All(entries.Skip(1), entry => Assert.Equal(OutboxMessages.ParentRejected, entry.LastError));
        Assert.Single(harness.Requests);

        await harness.Sync.Changes.RetryAsync(parent.Id, Cancellation);
        Assert.All(await harness.EntriesAsync(), entry => Assert.Equal(OutboxEntryStatus.Pending, entry.Status));
        harness.On("POST protocols/", SavedProtocol, HttpStatusCode.Created)
            .On("POST sections/", """{"id": 5}""", HttpStatusCode.Created)
            .On("POST steps/", """{"id": 6, "step_description": "Mix", "order": 0}""", HttpStatusCode.Created)
            .On("POST sessions/", """{"id": 7, "unique_id": "u", "enabled": true, "protocols": [77]}""", HttpStatusCode.Created);
        await harness.Sync.ReplayOutboxAsync();
        Assert.Empty(await harness.EntriesAsync());
        Assert.Contains("\"protocols\":[77]", harness.Requests[^1].Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AChildWaitsWhileItsParentCanStillBeSent()
    {
        var project = new CachedProject { ProjectName = "Kinases" };
        await harness.QueueAsync(project, OutboxOperationType.CreateProject);
        await harness.QueueAsync(
            new CachedInstrumentJob { JobName = "Run", ProjectClientId = project.ClientId }, OutboxOperationType.CreateInstrumentJob);
        harness.On("POST projects/", """{"detail": "Broken."}""", HttpStatusCode.BadGateway);

        await harness.Sync.ReplayOutboxAsync();

        var entries = await harness.EntriesAsync();
        Assert.Equal([OutboxEntryStatus.Failed, OutboxEntryStatus.Pending], entries.Select(entry => entry.Status));
        Assert.Equal(new ParentNotSyncedException().Message, entries[1].LastError);
        var outcomes = await harness.Sync.Changes.OutcomesAsync([entries[1].Id, Guid.Empty], Cancellation);
        Assert.Equal(OutboxOutcomeKind.Waiting, outcomes[entries[1].Id].Kind);
        Assert.Equal(OutboxOutcomeKind.Sent, outcomes[Guid.Empty].Kind);
    }

    [Fact]
    public async Task ARecordTheServerAlreadyAcceptedIsNotSentAgain()
    {
        var protocol = Protocol();
        protocol.ServerId = 77;
        await harness.QueueAsync(protocol, OutboxOperationType.CreateProtocol);

        await harness.Sync.ReplayOutboxAsync();

        Assert.Empty(harness.Requests);
        Assert.Empty(await harness.EntriesAsync());
    }

    [Fact]
    public async Task ARecordPulledBeforeItsReplyArrivedIsMergedIntoTheLocalOne()
    {
        var protocol = Protocol();
        await harness.QueueAsync(protocol, OutboxOperationType.CreateProtocol);
        var pulled = new CachedProtocol { ServerId = 77, ProtocolTitle = "Lysis", Enabled = true };
        await harness.SaveAsync(pulled, new CachedProtocolSection { ServerId = 5, Order = 0, ProtocolClientId = pulled.ClientId });
        harness.On("POST protocols/", SavedProtocol, HttpStatusCode.Created);

        await harness.Sync.ReplayOutboxAsync();

        var row = await harness.ReadAsync(context => context.Protocols.Include(saved => saved.Sections).SingleAsync(Cancellation));
        Assert.Equal(protocol.ClientId, row.ClientId);
        Assert.Equal(5, Assert.Single(row.Sections).ServerId);
    }

    [Fact]
    public async Task ANewerEditSurvivesTheReplyToAnOlderOne()
    {
        var reagent = new CachedStoredReagent { ServerId = 9, Quantity = 10, CurrentQuantity = 10, Notes = "first", StorageObjectServerId = 1 };
        await harness.QueueAsync(reagent, OutboxOperationType.UpdateStoredReagent);
        harness.On("PATCH stored-reagents/9/", (_, _) =>
        {
            using var context = harness.Notebook.CreateContext();
            context.StoredReagents.Single().Notes = "second";
            context.EnqueueAsync(OutboxOperationType.UpdateStoredReagent, reagent.ClientId, Cancellation).GetAwaiter().GetResult();
            context.SaveChanges();
            return StubHandler.Json(SavedStoredReagent);
        });
        await harness.Sync.ReplayOutboxAsync();
        var row = await harness.RowAsync<CachedStoredReagent>(reagent.ClientId);
        Assert.Equal(("second", 8), (row.Notes, row.CurrentQuantity));
        Assert.Single(await harness.EntriesAsync());

        harness.On("PATCH stored-reagents/9/", "{}", HttpStatusCode.BadGateway)
            .On("GET stored-reagents/", SyncHarness.Page(SavedStoredReagent));
        await harness.Sync.SyncAllAsync();
        Assert.Equal("second", (await harness.RowAsync<CachedStoredReagent>(reagent.ClientId)).Notes);
    }

    [Fact]
    public async Task ATimerStartedOfflineWaitsForItsSessionAndStepThenSyncs()
    {
        var session = new CachedSession { Enabled = true, Status = "draft" };
        var timer = new CachedTimeKeeper { SessionClientId = session.ClientId, CurrentDuration = 60, OriginalDuration = 60 };
        await harness.SaveAsync(session, timer);
        await harness.SaveAsync(context => context.EnqueueAsync(new TimeKeeperActionPayload(TimeKeeperAction.Start), timer.ClientId, Cancellation));
        await harness.Sync.ReplayOutboxAsync();
        Assert.Empty(harness.Requests);
        Assert.Equal(OutboxEntryStatus.Pending, Assert.Single(await harness.EntriesAsync()).Status);

        await harness.SaveAsync(async context => (await context.Sessions.SingleAsync(Cancellation)).ServerId = 3);
        const string saved = """{"id": 8, "session": 3, "started": true, "start_time": "2027-01-01T10:00:00Z", "current_duration": 60, "original_duration": 60}""";
        harness.On("POST time-keepers/", saved, HttpStatusCode.Created)
            .On("POST time-keepers/8/start_timer/", $$"""{"message": "ok", "time_keeper": {{saved}}}""");
        await harness.Sync.ReplayOutboxAsync();

        Assert.Empty(await harness.EntriesAsync());
        Assert.True((await harness.RowAsync<CachedTimeKeeper>(timer.ClientId)).Started);
    }

    [Fact]
    public async Task AFileNoteUploadsOnceAndKeepsATranscriptWrittenMeanwhile()
    {
        var job = new CachedInstrumentJob { ServerId = 4 };
        var note = new CachedInstrumentJobNote
        {
            InstrumentJobClientId = job.ClientId,
            AnnotationText = "",
            AnnotationType = "audio",
            PendingFileName = "note.m4a",
        };
        Directory.CreateDirectory(harness.Notebook.Paths.AttachmentsDirectory);
        var file = Path.Combine(harness.Notebook.Paths.AttachmentsDirectory, "note.m4a");
        await File.WriteAllTextAsync(file, "sound", Cancellation);
        await harness.SaveAsync(job);
        await harness.QueueAsync(note, OutboxOperationType.CreateInstrumentJobFileNote);
        harness.On("POST upload/instrument-job-annotation-chunks/", (_, _) =>
        {
            using var context = harness.Notebook.CreateContext();
            context.InstrumentJobNotes.Single().Transcription = "Hello";
            context.SaveChanges();
            return StubHandler.Json("""{"instrument_job_annotation_id": 12}""");
        });
        harness.On("PATCH instrument-job-annotations/12/", """{"id": 12, "instrument_job": 4, "role": "user", "order": 0}""");

        await harness.Sync.ReplayOutboxAsync();

        Assert.False(File.Exists(file));
        Assert.Contains("name=\"auto_transcribe\"\r\n\r\ntrue", harness.Requests[0].Body.ReplaceLineEndings("\r\n"), StringComparison.Ordinal);
        Assert.Equal(OutboxOperationType.UpdateInstrumentJobNoteTranscription, Assert.Single(await harness.EntriesAsync()).OperationType);
        await harness.Sync.ReplayOutboxAsync();
        Assert.Empty(await harness.EntriesAsync());
        Assert.Contains("Hello", harness.Requests[^1].Body, StringComparison.Ordinal);
        Assert.Equal((12, "Hello"), await harness.ReadAsync(
            async context => (await context.InstrumentJobNotes.SingleAsync(Cancellation)) is { } row ? (row.ServerId, row.Transcription) : default));
    }

    [Fact]
    public async Task AMissingFileIsReportedAndKeepsTheNote()
    {
        var session = new CachedSession { ServerId = 3, Enabled = true, Status = "draft" };
        await harness.SaveAsync(session);
        await harness.QueueAsync(
            new CachedSessionAnnotation
            {
                SessionClientId = session.ClientId,
                AnnotationText = "",
                AnnotationType = "image",
                PendingFileName = "gone.jpg",
            },
            OutboxOperationType.CreateSessionImageAnnotation);

        await harness.Sync.ReplayOutboxAsync();

        var entry = Assert.Single(await harness.EntriesAsync());
        Assert.Equal(OutboxEntryStatus.Failed, entry.Status);
        Assert.Equal("The file for this note is missing from this computer.", entry.LastError);
        Assert.Empty(harness.Requests);
    }

    [Fact]
    public async Task AJobNoteAsksTheServerToTranscribeItOnlyWithoutATranscript()
    {
        var job = new CachedInstrumentJob { ServerId = 4 };
        var silent = new CachedInstrumentJobNote { ServerId = 12, InstrumentJobClientId = job.ClientId, AnnotationText = "" };
        var written = new CachedInstrumentJobNote
        {
            ServerId = 13,
            InstrumentJobClientId = job.ClientId,
            AnnotationText = "",
            Transcription = "Done",
        };
        await harness.SaveAsync(job);
        await harness.QueueAsync(silent, OutboxOperationType.RequestInstrumentJobNoteTranscription);
        await harness.QueueAsync(written, OutboxOperationType.RequestInstrumentJobNoteTranscription);
        harness.On("POST instrument-job-annotations/12/retrigger_transcription/", "{}");

        await harness.Sync.ReplayOutboxAsync();

        Assert.Empty(await harness.EntriesAsync());
        Assert.Equal("POST instrument-job-annotations/12/retrigger_transcription/", Assert.Single(harness.Requests).Route);
    }

    [Fact]
    public async Task StoppingLeavesTheChangeBeingSentReadyToSendAgain()
    {
        await harness.QueueAsync(Protocol(), OutboxOperationType.CreateProtocol);
        Task stopped = Task.CompletedTask;
        harness.On("POST protocols/", (_, _) =>
        {
            stopped = harness.Sync.StopAsync();
            return StubHandler.Json(SavedProtocol, HttpStatusCode.Created);
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(harness.Sync.ReplayOutboxAsync);
        await stopped;

        var entry = Assert.Single(await harness.EntriesAsync());
        Assert.Equal((OutboxEntryStatus.Pending, 0, null), (entry.Status, entry.RetryCount, entry.LastError));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(harness.Sync.ReplayOutboxAsync);
        harness.On("POST protocols/", SavedProtocol, HttpStatusCode.Created).Sync.Resume();
        await harness.Sync.ReplayOutboxAsync();
        Assert.Empty(await harness.EntriesAsync());
    }

    [Fact]
    public async Task ProgressNamesEachChangeAndEndsWhenDone()
    {
        await harness.QueueAsync(Protocol(), OutboxOperationType.CreateProtocol);
        harness.On("POST protocols/", SavedProtocol, HttpStatusCode.Created);
        var seen = new List<SyncProgress?>();
        harness.Sync.ProgressChanged += seen.Add;

        await harness.Sync.ReplayOutboxAsync();

        Assert.Equal([new SyncProgress(SyncDirection.Push, $"Pushing {OutboxOperationType.CreateProtocol.Label()}…"), null], seen);
    }

    [Fact]
    public async Task DiscardingRemovesOnlyTheQueuedChange()
    {
        var entry = await harness.QueueAsync(Protocol(), OutboxOperationType.CreateProtocol);

        await harness.Sync.Changes.DiscardAsync(entry.Id, Cancellation);

        Assert.Empty(await harness.EntriesAsync());
        Assert.Equal(1, await harness.ReadAsync(context => context.Protocols.CountAsync(Cancellation)));
    }

    private static CachedProtocol Protocol() => new() { ProtocolTitle = "Lysis", Enabled = true };
}

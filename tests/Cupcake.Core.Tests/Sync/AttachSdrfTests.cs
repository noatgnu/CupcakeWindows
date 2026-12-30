using System.Net;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Xunit;

namespace Cupcake.Core.Tests.Sync;

public sealed class AttachSdrfTests : IDisposable
{
    private const string Column =
        """{"id": 1, "name": "organism", "type": "characteristics", "not_applicable": false, "not_available": false, "mandatory": false, "hidden": false, "readonly": false, "staff_only": false}""";

    private const string Import = "POST metadata-management/import_sdrf_file/";
    private readonly List<AttachSdrfEvent> events = [];
    private readonly Queue<AttachSdrfReupload> reuploads = [];
    private readonly CachedInstrumentJob job = new() { ServerId = 30, JobName = "Run" };
    private readonly SyncHarness harness;

    public AttachSdrfTests()
    {
        harness = new SyncHarness(attachEvent =>
        {
            events.Add(attachEvent);
            return Task.FromResult(reuploads.TryDequeue(out var next) ? next : null);
        });
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose() => harness.Dispose();

    [Fact]
    public async Task ATimedOutImportReusesTheTableAndANewVersionUsesANewKey()
    {
        await QueueAsync();
        harness.On("GET instrument-jobs/30/", Job("null"))
            .On("POST metadata-tables/", Table(), HttpStatusCode.Created)
            .On("PATCH instrument-jobs/30/", Job("300"))
            .On("GET metadata-tables/300/", Table(Column))
            .On(Import, (_, _) => SyncHarness.NoConnection());
        await harness.Sync.ReplayOutboxAsync();
        await harness.Sync.ReplayOutboxAsync();
        Assert.Empty(events);
        await harness.SaveAsync(context => context.UpdateQueuedAttachAsync(job.ClientId, "second", 2, 2, Cancellation));

        harness.On(Import, """{"message": "ok"}""");
        await harness.Sync.ReplayOutboxAsync();

        Assert.Empty(await harness.EntriesAsync());
        Assert.Single(harness.Requests, request => request.Route == "POST metadata-tables/");
        var imports = harness.Requests.Where(request => request.Route == Import).ToList();
        Assert.Equal(3, imports.Count);
        Assert.Equal(imports[0].IdempotencyKey, imports[1].IdempotencyKey);
        Assert.NotEqual(imports[1].IdempotencyKey, imports[2].IdempotencyKey);
        Assert.All(imports, request => Assert.Matches("^[a-z0-9._:-]{8,128}$", request.IdempotencyKey!));
        Assert.Contains("second", imports[2].Body, StringComparison.Ordinal);
        Assert.Equal(300, (await harness.RowAsync<CachedInstrumentJob>(job.ClientId)).MetadataTableServerId);
        Assert.IsType<AttachSdrfEvent.Succeeded>(Assert.Single(events));
    }

    [Fact]
    public async Task ATableWithDataIsReplacedOnlyAfterRetry()
    {
        await QueueAsync();
        harness.On("GET instrument-jobs/30/", Job("300")).On("GET metadata-tables/300/", Table(Column)).On(Import, """{"message": "ok"}""");

        await harness.Sync.ReplayOutboxAsync();

        var entry = Assert.Single(await harness.EntriesAsync());
        Assert.Equal(OutboxEntryStatus.Rejected, entry.Status);
        Assert.StartsWith("This job already has a metadata table on the server.", entry.LastError, StringComparison.Ordinal);
        Assert.DoesNotContain(harness.Requests, request => request.Route == Import);
        await harness.Sync.Changes.RetryAsync(entry.Id, Cancellation);
        await harness.Sync.ReplayOutboxAsync();
        Assert.Empty(await harness.EntriesAsync());
        Assert.Collection(
            events,
            failed => Assert.IsType<AttachSdrfEvent.Failed>(failed),
            requeued => Assert.IsType<AttachSdrfEvent.Requeued>(requeued),
            succeeded => Assert.IsType<AttachSdrfEvent.Succeeded>(succeeded));
    }

    [Fact]
    public async Task AFileChangedDuringTheUploadIsUploadedAgain()
    {
        job.MetadataTableServerId = 300;
        await QueueAsync();
        reuploads.Enqueue(new AttachSdrfReupload("changed", 2, 3));
        harness.On("GET metadata-tables/300/", Table()).On(Import, """{"message": "ok"}""");

        await harness.Sync.ReplayOutboxAsync();

        var imports = harness.Requests.Where(request => request.Route == Import).ToList();
        Assert.Equal(2, imports.Count);
        Assert.Contains("changed", imports[1].Body, StringComparison.Ordinal);
        Assert.Equal([1, 2], events.Cast<AttachSdrfEvent.Succeeded>().Select(succeeded => succeeded.UploadedSnapshotVersion));
        Assert.Empty(await harness.EntriesAsync());
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, OutboxEntryStatus.Rejected, OutboxMessages.AttachForbidden)]
    [InlineData(HttpStatusCode.NotFound, OutboxEntryStatus.Rejected, OutboxMessages.AttachTargetDeleted)]
    [InlineData(HttpStatusCode.BadRequest, OutboxEntryStatus.Rejected, "Bad.")]
    [InlineData(HttpStatusCode.InternalServerError, OutboxEntryStatus.Pending, "Bad.")]
    public async Task FailuresAreReportedToTheFile(HttpStatusCode answer, OutboxEntryStatus status, string message)
    {
        job.MetadataTableServerId = 300;
        await QueueAsync();
        harness.On("GET metadata-tables/300/", Table()).On(Import, """{"detail": "Bad."}""", answer);

        await harness.Sync.ReplayOutboxAsync();

        var entry = Assert.Single(await harness.EntriesAsync());
        Assert.Equal((status, message), (entry.Status, entry.LastError));
        Assert.Equal(status == OutboxEntryStatus.Rejected ? [message] : [], events.Cast<AttachSdrfEvent.Failed>().Select(failed => failed.Reason));
        await harness.Sync.Changes.DiscardAsync(entry.Id, Cancellation);
        Assert.IsType<AttachSdrfEvent.Discarded>(events[^1]);
    }

    [Fact]
    public async Task AttachingAgainReplacesTheQueuedFile()
    {
        await QueueAsync();
        await harness.SaveAsync(context => context.EnqueueAttachAsync(Payload() with { TsvSnapshot = "other" }, Cancellation));

        var entry = Assert.Single(await harness.EntriesAsync());

        Assert.Equal("other", OutboxPayload.Read<AttachLocalSdrfToJobPayload>(entry).TsvSnapshot);
    }

    [Fact]
    public async Task AJobDeletedHereRejectsTheUpload()
    {
        await harness.SaveAsync(context => context.EnqueueAttachAsync(Payload(), Cancellation));

        await harness.Sync.ReplayOutboxAsync();

        Assert.Equal("The target job was deleted.", Assert.Single(await harness.EntriesAsync()).LastError);
        Assert.IsType<AttachSdrfEvent.Failed>(Assert.Single(events));
    }

    private static string Table(params string[] columns) =>
        $$"""{"id": 300, "name": "T", "sample_count": 2, "version": "1", "is_published": false, "can_edit": true, "columns": [{{string.Join(", ", columns)}}]}""";

    private static string Job(string table) =>
        $$"""{"id": 30, "job_name": "Run", "job_type": "analysis", "status": "draft", "metadata_table": {{table}}}""";

    private AttachLocalSdrfToJobPayload Payload() => new()
    {
        DocumentId = "d",
        FileName = "a.sdrf.tsv",
        JobClientId = job.ClientId,
        JobName = "Run",
        TsvSnapshot = "first",
        SnapshotVersion = 1,
        SampleCount = 2,
    };

    private async Task QueueAsync()
    {
        await harness.SaveAsync(job);
        await harness.SaveAsync(context => context.EnqueueAttachAsync(Payload(), Cancellation));
    }
}

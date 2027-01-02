using System.Net;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Cupcake.Core.Tests.Sync;

public sealed class MetadataEditTests : IDisposable
{
    private readonly SyncHarness harness = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose() => harness.Dispose();

    [Fact]
    public async Task OfflineEditsToSamplesOfOneColumnBecomeOneChange()
    {
        await SampleAsync(3, "c", "t1");
        var first = Assert.Single(await harness.EntriesAsync());
        await SampleAsync(1, "a", "t2");
        await BulkAsync("t3", new SampleValue(3, "C"), new SampleValue(2, "b"));
        await BulkAsync("t4");
        await ValueAsync("all", ColumnValueUpdateType.Default, "t5");

        var entries = await harness.EntriesAsync();
        Assert.Equal(2, entries.Count);
        Assert.NotEqual(first.Id, entries[0].Id);
        var merged = OutboxPayload.Read<BulkUpdateMetadataColumnValuesPayload>(entries[0]);
        Assert.Equal([new SampleValue(1, "a"), new SampleValue(2, "b"), new SampleValue(3, "C")], merged.Updates);
        Assert.Equal("t1", merged.ExpectedUpdatedAt);

        await ValueAsync("final", ColumnValueUpdateType.ReplaceAll, "t6");
        var replaced = OutboxPayload.Read<UpdateMetadataColumnValuePayload>(Assert.Single(await harness.EntriesAsync()));
        Assert.Equal(("final", "t1"), (replaced.Value, replaced.ExpectedUpdatedAt));
    }

    [Fact]
    public async Task ALaterEditIsCheckedAgainstTheVersionTheEarlierOneProduced()
    {
        await harness.SaveAsync(Column(5));
        await BulkAsync("t1", new SampleValue(1, "a"));
        await ValueAsync("all", ColumnValueUpdateType.Default, "t1");
        harness.On(
                "POST metadata-columns/5/bulk_update_sample_values/",
                $$"""{"message": "ok", "updated_count": 1, "failed_count": 0, "column": {{ColumnJson(5, "x", "t2")}}}""")
            .On("POST metadata-columns/5/update_column_value/", $$"""{"column": {{ColumnJson(5, "all", "t3")}}}""");

        await harness.Sync.ReplayOutboxAsync();

        Assert.Empty(await harness.EntriesAsync());
        Assert.Contains("\"expected_updated_at\":\"t1\"", harness.Requests[0].Body, StringComparison.Ordinal);
        Assert.Contains("\"expected_updated_at\":\"t2\"", harness.Requests[1].Body, StringComparison.Ordinal);
        var column = await harness.ReadAsync(context => context.MetadataColumns.SingleAsync(Cancellation));
        Assert.Equal(("all", "t3"), (column.Value, column.UpdatedAt));
    }

    [Fact]
    public async Task KeepMineResendsAConflictingEditWithoutTheVersionCheck()
    {
        var entry = await ConflictAsync();
        await harness.Sync.ReplayOutboxAsync();
        await harness.Sync.Changes.RetryAsync(entry.Id, Cancellation);
        Assert.Single(harness.Requests);
        Assert.Equal(OutboxEntryStatus.Conflict, Assert.Single(await harness.EntriesAsync()).Status);
        harness.On("POST metadata-columns/5/update_column_value/", $$"""{"column": {{ColumnJson(5, "mine", "t9")}}}""");

        await harness.Sync.Changes.KeepMineAsync(entry.Id, Cancellation);
        await harness.Sync.ReplayOutboxAsync();

        Assert.Empty(await harness.EntriesAsync());
        Assert.DoesNotContain("t1", harness.Requests[^1].Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UseServerFetchesTheTableAndDropsTheLocalEdit()
    {
        var entry = await ConflictAsync();
        await harness.SaveAsync(Column(-1), Column(6));
        harness.On("GET metadata-tables/2/", TableJson(2, ColumnJson(5, "theirs", "t9")));

        await harness.Sync.UseServerAsync(entry.Id);

        Assert.Empty(await harness.EntriesAsync());
        var columns = await harness.ReadAsync(context => context.MetadataColumns.OrderBy(column => column.ServerId).ToListAsync(Cancellation));
        Assert.Equal([-1L, 5L], columns.Select(column => column.ServerId));
        Assert.Equal("theirs", columns[1].Value);
    }

    [Theory]
    [InlineData("""[{"samples": "2", "value": "x"}]""", "before", "Yours: A · all samples", "Server: before · sample 1; x · sample 2")]
    [InlineData("""[{"samples": "1", "value": "A"}]""", "before", "Yours: A · sample 2", "Server: before · sample 2")]
    [InlineData("""[{"samples": "1-2", "value": "A"}]""", "before", "", ConflictComparison.Same)]
    public async Task AConflictShowsOnlyTheSamplesThatDiffer(string modifiers, string value, string mine, string server)
    {
        await harness.SaveAsync(Column(5));
        await BulkAsync("t1", new SampleValue(1, "A"), new SampleValue(2, "A"));
        harness.On("POST metadata-columns/5/bulk_update_sample_values/", """{"error": "Changed"}""", HttpStatusCode.Conflict)
            .On("GET metadata-tables/2/", TableJson(2, ColumnJson(5, value, "t9").Replace("\"updated_at\"", $"\"modifiers\": {modifiers}, \"updated_at\"", StringComparison.Ordinal)));
        await harness.Sync.ReplayOutboxAsync();

        var compared = Assert.Single(await harness.Sync.CompareConflictsAsync(isOnline: true)).Value;

        Assert.Equal(new ConflictComparison("organism in T", mine, server), compared);
    }

    [Theory]
    [InlineData(ColumnValueUpdateType.Default, "Yours: mine · default value", "Server: kept · default value")]
    [InlineData(ColumnValueUpdateType.ReplaceAll, "Yours: mine · all samples", "Server: own · all samples")]
    public async Task AConflictInTheDefaultIsShownWhenEverySampleHasItsOwnValue(ColumnValueUpdateType type, string mine, string server)
    {
        await harness.SaveAsync(Column(5));
        await ValueAsync("mine", type, "t1");
        harness.On("POST metadata-columns/5/update_column_value/", """{"error": "Changed"}""", HttpStatusCode.Conflict)
            .On("GET metadata-tables/2/", TableJson(2, ColumnJson(5, "kept", "t9").Replace(
                "\"updated_at\"", "\"modifiers\": [{\"samples\": \"1-2\", \"value\": \"own\"}], \"updated_at\"", StringComparison.Ordinal)));
        await harness.Sync.ReplayOutboxAsync();

        var compared = Assert.Single(await harness.Sync.CompareConflictsAsync(isOnline: true)).Value;

        Assert.Equal((mine, server), (compared.Mine, compared.Server));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AConflictShowsTheLocalValueWhenTheServerCannotBeRead(bool isOnline)
    {
        await ConflictAsync();
        harness.On("GET metadata-tables/2/", (_, _) => SyncHarness.NoConnection());
        var sent = harness.Requests.Count;

        var compared = Assert.Single(await harness.Sync.CompareConflictsAsync(isOnline)).Value;

        Assert.Equal(new ConflictComparison("organism", "Yours: mine", ConflictComparison.Unreadable), compared);
        Assert.Equal(isOnline, harness.Requests.Count > sent);
    }

    [Fact]
    public async Task UseServerLeavesOtherUnsentEditsAsTheyAre()
    {
        var entry = await ConflictAsync();
        var other = Column(6);
        other.Value = "unsent";
        await harness.SaveAsync(other);
        await harness.SaveAsync(context => context.EnqueueColumnValueAsync(
            new UpdateMetadataColumnValuePayload(6, 2, "unsent", null, ColumnValueUpdateType.Default, "t1"), Cancellation));
        harness.On("GET metadata-tables/2/", TableJson(2, ColumnJson(5, "theirs", "t9"), ColumnJson(6, "old", "t1")));

        await harness.Sync.UseServerAsync(entry.Id);

        Assert.NotEqual(entry.Id, Assert.Single(await harness.EntriesAsync()).Id);
        var columns = await harness.ReadAsync(context => context.MetadataColumns.OrderBy(column => column.ServerId).ToListAsync(Cancellation));
        Assert.Equal(["theirs", "unsent"], columns.Select(column => column.Value));
    }

    [Fact]
    public async Task UseServerKeepsTheEditWhenTheTableCannotBeFetched()
    {
        var entry = await ConflictAsync();
        harness.On("GET metadata-tables/2/", (_, _) => SyncHarness.NoConnection());

        await Assert.ThrowsAnyAsync<Exception>(() => harness.Sync.UseServerAsync(entry.Id));

        Assert.Equal(OutboxEntryStatus.Conflict, Assert.Single(await harness.EntriesAsync()).Status);
    }

    [Fact]
    public async Task AColumnAddedOfflineIsSentBeforeEditsToIt()
    {
        await harness.SaveAsync(Column(-1));
        await harness.SaveAsync(async context =>
        {
            await context.EnqueueAsync(
                new AddMetadataColumnPayload(2, "organism", "characteristics", LocalColumnServerId: -1), Guid.NewGuid(), Cancellation);
            await context.EnqueueColumnValueAsync(new UpdateMetadataColumnValuePayload(-1, 2, "human"), Cancellation);
        });
        harness.On("POST metadata-tables/2/add_column_with_auto_reorder/", "{}", HttpStatusCode.BadGateway);
        await harness.Sync.ReplayOutboxAsync();
        Assert.Single(harness.Requests);

        harness.On("POST metadata-tables/2/add_column_with_auto_reorder/", $$"""{"message": "ok", "column": {{ColumnJson(40, "", "t1")}}}""")
            .On("POST metadata-columns/40/update_column_value/", $$"""{"column": {{ColumnJson(40, "human", "t2")}}}""");
        await harness.Sync.ReplayOutboxAsync();

        Assert.Empty(await harness.EntriesAsync());
        var column = await harness.ReadAsync(context => context.MetadataColumns.SingleAsync(Cancellation));
        Assert.Equal((40, "human"), (column.ServerId, column.Value));
    }

    [Theory]
    [InlineData("2027-03-10T12:00:00Z", "mine")]
    [InlineData("2027-03-10T12:00:02+00:00", "theirs")]
    public async Task ARefreshThatStartedBeforeAnEditWasSentKeepsTheNewerValue(string readAt, string expected)
    {
        var column = Column(5);
        (column.Value, column.UpdatedAt) = ("mine", "2027-03-10T12:00:01Z");
        await harness.SaveAsync(new CachedMetadataTable { ServerId = 2, Name = "T" }, column);
        harness.On("GET metadata-tables/2/", TableJson(2, ColumnJson(5, "theirs", readAt)));
        await harness.Sync.Records.MetadataTableAsync(2, Cancellation);
        Assert.Equal(expected, (await harness.ReadAsync(context => context.MetadataColumns.SingleAsync(Cancellation))).Value);
    }

    private static CachedMetadataColumn Column(long id) =>
        new() { ServerId = id, MetadataTableServerId = 2, Name = "organism", Type = "characteristics", UpdatedAt = "t1" };

    private static string ColumnJson(long id, string value, string updatedAt) =>
        $$"""{"id": {{id}}, "name": "organism", "type": "characteristics", "value": "{{value}}", "updated_at": "{{updatedAt}}", "not_applicable": false, "not_available": false, "mandatory": false, "hidden": false, "readonly": false, "staff_only": false}""";

    private static string TableJson(long id, params string[] columns) =>
        $$"""{"id": {{id}}, "name": "T", "sample_count": 2, "version": "1", "is_published": false, "can_edit": true, "columns": [{{string.Join(", ", columns)}}]}""";

    private async Task<OutboxEntry> ConflictAsync()
    {
        await harness.SaveAsync(Column(5));
        await ValueAsync("mine", ColumnValueUpdateType.Default, "t1");
        harness.On("POST metadata-columns/5/update_column_value/", """{"error": "Changed"}""", HttpStatusCode.Conflict);
        await harness.Sync.ReplayOutboxAsync();
        var entry = Assert.Single(await harness.EntriesAsync());
        Assert.Equal((OutboxEntryStatus.Conflict, OutboxMessages.MetadataConflict), (entry.Status, entry.LastError));
        return entry;
    }

    private Task SampleAsync(int sample, string value, string expected) => harness.SaveAsync(context => context.EnqueueColumnValueAsync(
        new UpdateMetadataColumnValuePayload(5, 2, value, [sample], ColumnValueUpdateType.SampleSpecific, expected), Cancellation));

    private Task ValueAsync(string value, ColumnValueUpdateType type, string expected) => harness.SaveAsync(
        context => context.EnqueueColumnValueAsync(new UpdateMetadataColumnValuePayload(5, 2, value, null, type, expected), Cancellation));

    private Task BulkAsync(string expected, params SampleValue[] updates) => harness.SaveAsync(
        context => context.EnqueueSampleValuesAsync(new BulkUpdateMetadataColumnValuesPayload(5, 2, updates, expected), Cancellation));
}

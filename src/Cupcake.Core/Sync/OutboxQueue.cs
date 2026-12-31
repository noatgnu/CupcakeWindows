using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Sync;

public static class OutboxQueue
{
    public static Task<OutboxEntry> EnqueueAsync(
        this NotebookContext context, OutboxOperationType operation, Guid clientId, CancellationToken cancellationToken = default) =>
        AddAsync(context, operation, OutboxPayload.Empty, clientId, cancellationToken);

    public static Task<OutboxEntry> EnqueueAsync<TPayload>(
        this NotebookContext context, TPayload payload, Guid clientId, CancellationToken cancellationToken = default)
        where TPayload : IOutboxPayload =>
        AddAsync(context, TPayload.Operation, OutboxPayload.Write(payload), clientId, cancellationToken);

    public static async Task EnqueueSampleValuesAsync(
        this NotebookContext context, BulkUpdateMetadataColumnValuesPayload incoming, CancellationToken cancellationToken = default)
    {
        if (incoming.Updates.Count == 0)
        {
            return;
        }

        var values = new SortedDictionary<int, string>();
        string? expected = null;
        var table = incoming.TableServerId;
        foreach (var edit in await WaitingEditsAsync(context, incoming.ColumnServerId, cancellationToken).ConfigureAwait(false))
        {
            var updates = edit.Bulk?.Updates ?? SampleValues(edit.Single!);
            if (updates.Count == 0)
            {
                continue;
            }

            Merge(values, updates);
            expected ??= edit.ExpectedUpdatedAt;
            table ??= edit.TableServerId;
            context.Remove(edit.Entry);
        }

        Merge(values, incoming.Updates);
        await context.EnqueueAsync(
            incoming with
            {
                TableServerId = table,
                Updates = [.. values.Select(value => new SampleValue(value.Key, value.Value))],
                ExpectedUpdatedAt = expected ?? incoming.ExpectedUpdatedAt,
            },
            Guid.NewGuid(),
            cancellationToken).ConfigureAwait(false);
    }

    public static async Task EnqueueColumnValueAsync(
        this NotebookContext context, UpdateMetadataColumnValuePayload incoming, CancellationToken cancellationToken = default)
    {
        var edits = await WaitingEditsAsync(context, incoming.ColumnServerId, cancellationToken).ConfigureAwait(false);
        var samples = SampleValues(incoming);
        if (samples.Count > 0 && edits.Any(edit => edit.Bulk is not null || edit.Single!.ValueType == ColumnValueUpdateType.SampleSpecific))
        {
            await context.EnqueueSampleValuesAsync(
                new BulkUpdateMetadataColumnValuesPayload(
                    incoming.ColumnServerId, incoming.TableServerId, samples, incoming.ExpectedUpdatedAt),
                cancellationToken).ConfigureAwait(false);
            return;
        }

        string? expected = null;
        var table = incoming.TableServerId;
        foreach (var edit in edits)
        {
            if (incoming.ValueType != ColumnValueUpdateType.ReplaceAll && edit.Single?.ValueType != incoming.ValueType)
            {
                continue;
            }

            expected ??= edit.ExpectedUpdatedAt;
            table ??= edit.TableServerId;
            context.Remove(edit.Entry);
        }

        await context.EnqueueAsync(
            incoming with { TableServerId = table, ExpectedUpdatedAt = expected ?? incoming.ExpectedUpdatedAt },
            Guid.NewGuid(),
            cancellationToken).ConfigureAwait(false);
    }

    internal static async Task<bool> HasWaitingValuesAsync(
        this NotebookContext context, long columnServerId, CancellationToken cancellationToken) =>
        (await WaitingEditsAsync(context, columnServerId, cancellationToken).ConfigureAwait(false)).Count > 0;

    public static async Task<OutboxEntry> EnqueueAttachAsync(
        this NotebookContext context, AttachLocalSdrfToJobPayload payload, CancellationToken cancellationToken = default)
    {
        var waiting = await WaitingAttachesAsync(context, payload.JobClientId, cancellationToken).ConfigureAwait(false);
        if (waiting.Count == 0)
        {
            return await context.EnqueueAsync(payload, payload.JobClientId, cancellationToken).ConfigureAwait(false);
        }

        context.RemoveRange(waiting.Skip(1));
        waiting[0].PayloadJson = OutboxPayload.Write(payload);
        waiting[0].LastError = null;
        return waiting[0];
    }

    public static async Task UpdateQueuedAttachAsync(
        this NotebookContext context,
        Guid jobClientId,
        string tsvSnapshot,
        int snapshotVersion,
        int sampleCount,
        CancellationToken cancellationToken = default)
    {
        foreach (var entry in await WaitingAttachesAsync(context, jobClientId, cancellationToken).ConfigureAwait(false))
        {
            entry.PayloadJson = OutboxPayload.Write(OutboxPayload.Read<AttachLocalSdrfToJobPayload>(entry) with
            {
                TsvSnapshot = tsvSnapshot,
                SnapshotVersion = snapshotVersion,
                SampleCount = sampleCount,
            });
        }
    }

    public static async Task<OutboxEntry?> WaitingAttachAsync(
        this NotebookContext context, Guid jobClientId, CancellationToken cancellationToken = default) =>
        (await WaitingAttachesAsync(context, jobClientId, cancellationToken).ConfigureAwait(false)).FirstOrDefault();

    public static Task<bool> HasWaitingEntriesAsync(
        this NotebookContext context, Guid relatedClientId, CancellationToken cancellationToken = default) =>
        Waiting(context).AnyAsync(entry => entry.RelatedClientId == relatedClientId, cancellationToken);

    public static async Task RemoveEntriesAsync(
        this NotebookContext context, Guid relatedClientId, CancellationToken cancellationToken = default) =>
        context.RemoveRange(await context.OutboxEntries
            .Where(entry => entry.RelatedClientId == relatedClientId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false));

    internal static IQueryable<OutboxEntry> Waiting(NotebookContext context) => context.OutboxEntries
        .Where(entry => entry.Status != OutboxEntryStatus.Rejected && entry.Status != OutboxEntryStatus.Conflict)
        .OrderBy(entry => entry.Sequence);

    internal static async Task RestampMetadataAsync(
        this NotebookContext context,
        Guid sentEntryId,
        long columnServerId,
        string? sentUpdatedAt,
        string? updatedAt,
        CancellationToken cancellationToken)
    {
        if (sentUpdatedAt is null || updatedAt is null || sentUpdatedAt == updatedAt)
        {
            return;
        }

        foreach (var edit in await EditsAsync(context.OutboxEntries, columnServerId, cancellationToken).ConfigureAwait(false))
        {
            if (edit.Entry.Id != sentEntryId && edit.ExpectedUpdatedAt == sentUpdatedAt)
            {
                edit.Entry.PayloadJson = edit.Bulk is { } bulk
                    ? OutboxPayload.Write(bulk with { ExpectedUpdatedAt = updatedAt })
                    : OutboxPayload.Write(edit.Single! with { ExpectedUpdatedAt = updatedAt });
            }
        }
    }

    internal static async Task RemapMetadataColumnAsync(
        this NotebookContext context, long localColumnId, long columnServerId, CancellationToken cancellationToken)
    {
        foreach (var edit in await EditsAsync(context.OutboxEntries, localColumnId, cancellationToken).ConfigureAwait(false))
        {
            edit.Entry.PayloadJson = edit.Bulk is { } bulk
                ? OutboxPayload.Write(bulk with { ColumnServerId = columnServerId })
                : OutboxPayload.Write(edit.Single! with { ColumnServerId = columnServerId });
        }
    }

    private static async Task<OutboxEntry> AddAsync(
        NotebookContext context,
        OutboxOperationType operation,
        string payloadJson,
        Guid clientId,
        CancellationToken cancellationToken)
    {
        context.LastOutboxSequence ??=
            await context.OutboxEntries.MaxAsync(entry => (int?)entry.Sequence, cancellationToken).ConfigureAwait(false) ?? 0;
        var entry = new OutboxEntry
        {
            OperationType = operation,
            PayloadJson = payloadJson,
            RelatedClientId = clientId,
            Sequence = (++context.LastOutboxSequence).Value,
        };
        context.Add(entry);
        return entry;
    }

    private static Task<List<OutboxEntry>> WaitingAttachesAsync(
        NotebookContext context, Guid jobClientId, CancellationToken cancellationToken) =>
        context.OutboxEntries
            .Where(entry => entry.OperationType == OutboxOperationType.AttachLocalSdrfToJob
                && entry.RelatedClientId == jobClientId
                && entry.Status == OutboxEntryStatus.Pending)
            .OrderBy(entry => entry.Sequence)
            .ToListAsync(cancellationToken);

    private static Task<List<MetadataEdit>> WaitingEditsAsync(
        NotebookContext context, long columnServerId, CancellationToken cancellationToken) =>
        EditsAsync(Waiting(context), columnServerId, cancellationToken);

    private static async Task<List<MetadataEdit>> EditsAsync(
        IQueryable<OutboxEntry> entries, long columnServerId, CancellationToken cancellationToken)
    {
        var rows = await entries
            .Where(entry => entry.OperationType == OutboxOperationType.UpdateMetadataColumnValue
                || entry.OperationType == OutboxOperationType.BulkUpdateMetadataColumnValues)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return [.. rows.Select(MetadataEdit.From).Where(edit => edit.ColumnServerId == columnServerId)];
    }

    private static List<SampleValue> SampleValues(UpdateMetadataColumnValuePayload payload) =>
        payload.ValueType == ColumnValueUpdateType.SampleSpecific
            ? [.. (payload.SampleIndices ?? []).Select(index => new SampleValue(index, payload.Value))]
            : [];

    private static void Merge(SortedDictionary<int, string> values, IEnumerable<SampleValue> updates)
    {
        foreach (var update in updates)
        {
            values[update.SampleIndex] = update.Value;
        }
    }
}

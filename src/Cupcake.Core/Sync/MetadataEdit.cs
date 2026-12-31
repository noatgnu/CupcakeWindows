using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks.Entities;

namespace Cupcake.Core.Sync;

internal sealed record MetadataEdit(
    OutboxEntry Entry, UpdateMetadataColumnValuePayload? Single, BulkUpdateMetadataColumnValuesPayload? Bulk)
{
    public long ColumnServerId => Bulk?.ColumnServerId ?? Single!.ColumnServerId;

    public long? TableServerId => Bulk is null ? Single!.TableServerId : Bulk.TableServerId;

    public string? ExpectedUpdatedAt => Bulk is null ? Single!.ExpectedUpdatedAt : Bulk.ExpectedUpdatedAt;

    public IReadOnlyList<int>? Samples =>
        Bulk is not null ? [.. Bulk.Updates.Select(update => update.SampleIndex)]
        : Single!.ValueType == ColumnValueUpdateType.SampleSpecific ? Single.SampleIndices ?? []
        : null;

    public static bool IsEdit(OutboxEntry entry) =>
        entry.OperationType is OutboxOperationType.UpdateMetadataColumnValue or OutboxOperationType.BulkUpdateMetadataColumnValues;

    public static MetadataEdit From(OutboxEntry entry) =>
        entry.OperationType == OutboxOperationType.BulkUpdateMetadataColumnValues
            ? new MetadataEdit(entry, null, OutboxPayload.Read<BulkUpdateMetadataColumnValuesPayload>(entry))
            : new MetadataEdit(entry, OutboxPayload.Read<UpdateMetadataColumnValuePayload>(entry), null);
}

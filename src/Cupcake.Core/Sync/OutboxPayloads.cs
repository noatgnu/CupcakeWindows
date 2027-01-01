using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks.Entities;

namespace Cupcake.Core.Sync;

public interface IOutboxPayload
{
    static abstract OutboxOperationType Operation { get; }
}

public sealed record CreateProtocolPayload(string Title, string? Description, bool Enabled) : IOutboxPayload
{
    public static OutboxOperationType Operation => OutboxOperationType.CreateProtocol;
}

public sealed record DeleteStoredReagentPayload(long ServerId) : IOutboxPayload
{
    public static OutboxOperationType Operation => OutboxOperationType.DeleteStoredReagent;
}

public sealed record DeleteFavouriteMetadataOptionPayload(long ServerId) : IOutboxPayload
{
    public static OutboxOperationType Operation => OutboxOperationType.DeleteFavouriteMetadataOption;
}

public sealed record DeleteTranscriptionTermPayload(long ServerId) : IOutboxPayload
{
    public static OutboxOperationType Operation => OutboxOperationType.DeleteTranscriptionTerm;
}

public sealed record UpdateStorageObjectAccessPayload(long ServerId) : IOutboxPayload
{
    public static OutboxOperationType Operation => OutboxOperationType.UpdateStorageObjectAccess;
}

public sealed record TimeKeeperActionPayload(TimeKeeperAction Action) : IOutboxPayload
{
    public static OutboxOperationType Operation => OutboxOperationType.SyncTimeKeeperAction;
}

public sealed record SetSessionAnnotationMetadataValuePayload(string ColumnName, string Value) : IOutboxPayload
{
    public static OutboxOperationType Operation => OutboxOperationType.SetSessionAnnotationMetadataValue;
}

public sealed record AddMetadataColumnPayload(
    long TableServerId,
    string Name,
    string Type,
    string? OntologyType = null,
    string? Value = null,
    long? LocalColumnServerId = null,
    long? TemplateServerId = null,
    string? SchemaName = null) : IOutboxPayload
{
    public static OutboxOperationType Operation => OutboxOperationType.AddMetadataColumn;
}

public sealed record UpdateMetadataColumnValuePayload(
    long ColumnServerId,
    long? TableServerId,
    string Value,
    IReadOnlyList<int>? SampleIndices = null,
    ColumnValueUpdateType ValueType = ColumnValueUpdateType.Default,
    string? ExpectedUpdatedAt = null) : IOutboxPayload
{
    public static OutboxOperationType Operation => OutboxOperationType.UpdateMetadataColumnValue;
}

public sealed record SampleValue(int SampleIndex, string Value);

public sealed record BulkUpdateMetadataColumnValuesPayload(
    long ColumnServerId,
    long? TableServerId,
    IReadOnlyList<SampleValue> Updates,
    string? ExpectedUpdatedAt = null) : IOutboxPayload
{
    public static OutboxOperationType Operation => OutboxOperationType.BulkUpdateMetadataColumnValues;
}

public sealed record AttachLocalSdrfToJobPayload : IOutboxPayload
{
    public static OutboxOperationType Operation => OutboxOperationType.AttachLocalSdrfToJob;

    public required string DocumentId { get; init; }

    public required string FileName { get; init; }

    public required Guid JobClientId { get; init; }

    public required string JobName { get; init; }

    public long? JobServerId { get; init; }

    public long? MetadataTableServerId { get; init; }

    public bool ReplaceExisting { get; init; } = true;

    public required string TsvSnapshot { get; init; }

    public required int SnapshotVersion { get; init; }

    public required int SampleCount { get; init; }
}

public static class OutboxPayload
{
    public const string Empty = "{}";

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = new SwiftPropertyNames(),
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        RespectNullableAnnotations = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { RequireValues } },
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Write<TPayload>(TPayload payload)
        where TPayload : IOutboxPayload => JsonSerializer.Serialize(payload, Options);

    public static TPayload Read<TPayload>(OutboxEntry entry)
        where TPayload : IOutboxPayload
    {
        if (entry.OperationType != TPayload.Operation)
        {
            throw new ArgumentException($"A {entry.OperationType} change has no {typeof(TPayload).Name}.", nameof(entry));
        }

        try
        {
            return JsonSerializer.Deserialize<TPayload>(entry.PayloadJson, Options) ?? throw new JsonException("The payload was null.");
        }
        catch (JsonException exception)
        {
            throw new SyncException("Cupcake can't read this saved change.", exception);
        }
    }

    private static void RequireValues(JsonTypeInfo type)
    {
        foreach (var property in type.Properties.Where(
            property => property.AssociatedParameter is { HasDefaultValue: false, IsNullable: false, IsMemberInitializer: false }))
        {
            property.IsRequired = true;
        }
    }

    private sealed class SwiftPropertyNames : JsonNamingPolicy
    {
        public override string ConvertName(string name)
        {
            var camelCase = CamelCase.ConvertName(name);
            return camelCase.EndsWith("Id", StringComparison.Ordinal) ? $"{camelCase[..^2]}ID" : camelCase;
        }
    }
}

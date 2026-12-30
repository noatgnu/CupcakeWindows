using System.Text.Json.Serialization;
using Cupcake.Core.Networking.Json;

namespace Cupcake.Core.Networking.Dtos;

public sealed record StorageObjectDto
{
    public required long Id { get; init; }

    public required string ObjectType { get; init; }

    public required string ObjectName { get; init; }

    public string? ObjectDescription { get; init; }

    public long? StoredAt { get; init; }

    public IReadOnlyList<long>? AccessLabGroups { get; init; }

    public string? PngBase64 { get; init; }

    public string? CreatedAt { get; init; }

    public string? UpdatedAt { get; init; }
}

public sealed record CreateStorageObjectRequest
{
    public required string ObjectName { get; init; }

    public required string ObjectType { get; init; }

    public string? ObjectDescription { get; init; }

    public long? StoredAt { get; init; }
}

public sealed record UpdateStorageObjectRequest
{
    public string? ObjectName { get; init; }

    public string? ObjectType { get; init; }

    public string? ObjectDescription { get; init; }

    public IReadOnlyList<long>? AccessLabGroups { get; init; }

    public string? PngBase64 { get; init; }
}

public sealed record ReagentDto
{
    public required long Id { get; init; }

    public required string Name { get; init; }

    public required string Unit { get; init; }

    public string? CreatedAt { get; init; }

    public string? UpdatedAt { get; init; }
}

public sealed record StoredReagentDto
{
    public required long Id { get; init; }

    public long? Reagent { get; init; }

    public string? ReagentName { get; init; }

    public string? ReagentUnit { get; init; }

    public long? StorageObject { get; init; }

    public string? StorageObjectName { get; init; }

    public required double Quantity { get; init; }

    public required double CurrentQuantity { get; init; }

    public string? Barcode { get; init; }

    public string? ExpirationDate { get; init; }

    public double? LowStockThreshold { get; init; }

    public string? MolecularWeight { get; init; }

    public string? Notes { get; init; }

    [DefaultIfNull]
    public bool Shareable { get; init; } = false;

    [DefaultIfNull]
    public bool AccessAll { get; init; } = false;

    [DefaultIfNull]
    public IReadOnlyList<long> AccessUsers { get; init; } = [];

    [DefaultIfNull]
    public IReadOnlyList<long> AccessLabGroups { get; init; } = [];

    [DefaultIfNull]
    public bool NotifyOnLowStock { get; init; } = false;

    public string? PngBase64 { get; init; }

    public long? MetadataTableId { get; init; }

    public string? MetadataTableName { get; init; }

    public string? CreatedAt { get; init; }

    public string? UpdatedAt { get; init; }
}

public sealed record CreateStoredReagentRequest
{
    public required long Reagent { get; init; }

    public required long StorageObject { get; init; }

    public required double Quantity { get; init; }

    public string? Barcode { get; init; }

    public string? ExpirationDate { get; init; }

    public double? LowStockThreshold { get; init; }

    public string? MolecularWeight { get; init; }

    public string? Notes { get; init; }

    public bool Shareable { get; init; }

    public bool AccessAll { get; init; }

    public bool NotifyOnLowStock { get; init; }

    public string? PngBase64 { get; init; }
}

public sealed record UpdateStoredReagentRequest
{
    public long? StorageObject { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? Barcode { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? ExpirationDate { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public double? LowStockThreshold { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? MolecularWeight { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? Notes { get; init; }

    public required bool Shareable { get; init; }

    public required bool AccessAll { get; init; }

    public required IReadOnlyList<long> AccessUsers { get; init; }

    public required IReadOnlyList<long> AccessLabGroups { get; init; }

    public required bool NotifyOnLowStock { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? PngBase64 { get; init; }
}

public sealed record CreateReagentActionRequest
{
    public required long Reagent { get; init; }

    public required string ActionType { get; init; }

    public required double Quantity { get; init; }

    public string? Notes { get; init; }

    public long? Session { get; init; }

    public long? Step { get; init; }

    public long? StepReagent { get; init; }
}

public sealed record ReagentActionDto
{
    public required long Id { get; init; }

    public required long Reagent { get; init; }

    public required string ActionType { get; init; }

    public required double Quantity { get; init; }

    public string? Notes { get; init; }

    public long? Session { get; init; }

    public long? Step { get; init; }

    public long? StepReagent { get; init; }

    public long? User { get; init; }

    public string? UserUsername { get; init; }
}

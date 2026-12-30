namespace Cupcake.Core.Notebooks.Entities;

public sealed class CachedStoredReagent : ITrackedResource, IServerLinked
{
    public Guid ClientId { get; set; } = Guid.NewGuid();

    public long? ServerId { get; set; }

    public long? ReagentServerId { get; set; }

    public Guid? ReagentClientId { get; set; }

    public string? ReagentName { get; set; }

    public string? ReagentUnit { get; set; }

    public long? StorageObjectServerId { get; set; }

    public string? StorageObjectName { get; set; }

    public required double Quantity { get; set; }

    public required double CurrentQuantity { get; set; }

    public string? Barcode { get; set; }

    public string? ExpirationDate { get; set; }

    public double? LowStockThreshold { get; set; }

    public double? MolecularWeight { get; set; }

    public string? Notes { get; set; }

    public bool Shareable { get; set; }

    public bool AccessAll { get; set; }

    public List<long> AccessUsers { get; set; } = [];

    public List<long> AccessLabGroups { get; set; } = [];

    public bool NotifyOnLowStock { get; set; }

    public string? PngBase64 { get; set; }

    public long? MetadataTableServerId { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset? MissingSince { get; set; }

    long? ITrackedResource.TrackedServerId => ServerId;
}

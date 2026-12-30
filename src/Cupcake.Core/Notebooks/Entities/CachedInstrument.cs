namespace Cupcake.Core.Notebooks.Entities;

public sealed class CachedInstrument : ITrackedResource, IServerKeyed
{
    public required long ServerId { get; set; }

    public required string InstrumentName { get; set; }

    public string? InstrumentDescription { get; set; }

    public required bool Enabled { get; set; }

    public required bool AcceptsBookings { get; set; }

    public required bool AllowOverlappingBookings { get; set; }

    public required bool MaintenanceOverdue { get; set; }

    public long? MetadataTableServerId { get; set; }

    public long? OwnerServerId { get; set; }

    public bool IsVaulted { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset? MissingSince { get; set; }

    long? ITrackedResource.TrackedServerId => ServerId;
}

namespace Cupcake.Core.Notebooks.Entities;

public sealed class CachedProtocol : ITrackedResource, IServerLinked
{
    public Guid ClientId { get; set; } = Guid.NewGuid();

    public long? ServerId { get; set; }

    public required string ProtocolTitle { get; set; }

    public string? ProtocolDescription { get; set; }

    public required bool Enabled { get; set; }

    public bool IsLocallyAuthored { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset? MissingSince { get; set; }

    public long? OwnerServerId { get; set; }

    public List<long> EditorServerIds { get; set; } = [];

    public List<long> ViewerServerIds { get; set; } = [];

    public List<CachedProtocolSection> Sections { get; set; } = [];

    long? ITrackedResource.TrackedServerId => ServerId;
}

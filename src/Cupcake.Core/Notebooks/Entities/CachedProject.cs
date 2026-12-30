namespace Cupcake.Core.Notebooks.Entities;

public sealed class CachedProject : ITrackedResource, IServerLinked
{
    public Guid ClientId { get; set; } = Guid.NewGuid();

    public long? ServerId { get; set; }

    public required string ProjectName { get; set; }

    public string? ProjectDescription { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset? MissingSince { get; set; }

    long? ITrackedResource.TrackedServerId => ServerId;
}

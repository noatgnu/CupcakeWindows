namespace Cupcake.Core.Notebooks.Entities;

public sealed class CachedStorageObject : IServerKeyed
{
    public required long ServerId { get; set; }

    public required string ObjectType { get; set; }

    public required string ObjectName { get; set; }

    public string? ObjectDescription { get; set; }

    public long? StoredAtServerId { get; set; }

    public List<long> AccessLabGroups { get; set; } = [];

    public string? PngBase64 { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

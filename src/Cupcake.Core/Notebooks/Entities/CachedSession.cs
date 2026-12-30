namespace Cupcake.Core.Notebooks.Entities;

public sealed class CachedSession : IServerLinked
{
    public Guid ClientId { get; set; } = Guid.NewGuid();

    public long? ServerId { get; set; }

    public string? UniqueId { get; set; }

    public string? Name { get; set; }

    public required bool Enabled { get; set; }

    public bool? IsRunning { get; set; }

    public required string Status { get; set; }

    public List<long>? ProjectServerIds { get; set; }

    public List<long> ProtocolServerIds { get; set; } = [];

    public List<Guid> ProtocolClientIds { get; set; } = [];

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Guid? LastViewedStepClientId { get; set; }

    public long? OwnerServerId { get; set; }

    public List<long> EditorServerIds { get; set; } = [];

    public List<long> ViewerServerIds { get; set; } = [];
}

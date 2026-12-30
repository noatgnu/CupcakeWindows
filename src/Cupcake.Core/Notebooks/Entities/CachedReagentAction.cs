namespace Cupcake.Core.Notebooks.Entities;

public sealed class CachedReagentAction : IServerLinked
{
    public Guid ClientId { get; set; } = Guid.NewGuid();

    public long? ServerId { get; set; }

    public required Guid StoredReagentClientId { get; set; }

    public required string ActionType { get; set; }

    public required double Quantity { get; set; }

    public string? Notes { get; set; }

    public long? SessionServerId { get; set; }

    public long? StepServerId { get; set; }

    public long? StepReagentServerId { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

namespace Cupcake.Core.Notebooks.Entities;

public sealed class CachedTimeKeeper : IServerLinked
{
    public Guid ClientId { get; set; } = Guid.NewGuid();

    public long? ServerId { get; set; }

    public required Guid SessionClientId { get; set; }

    public Guid? StepClientId { get; set; }

    public bool Started { get; set; }

    public string? StartTime { get; set; }

    public required int CurrentDuration { get; set; }

    public required int OriginalDuration { get; set; }
}

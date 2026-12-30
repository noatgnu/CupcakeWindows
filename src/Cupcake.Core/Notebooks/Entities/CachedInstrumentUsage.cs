namespace Cupcake.Core.Notebooks.Entities;

public sealed class CachedInstrumentUsage : IServerLinked
{
    public Guid ClientId { get; set; } = Guid.NewGuid();

    public long? ServerId { get; set; }

    public required long InstrumentServerId { get; set; }

    public required string InstrumentName { get; set; }

    public string? TimeStarted { get; set; }

    public string? TimeEnded { get; set; }

    public required string UsageDescription { get; set; }

    public required bool Approved { get; set; }

    public required bool Maintenance { get; set; }
}

namespace Cupcake.Core.Notebooks.Entities;

public sealed class CachedStepReagent : IServerLinked
{
    public Guid ClientId { get; set; } = Guid.NewGuid();

    public long? ServerId { get; set; }

    public required Guid StepClientId { get; set; }

    public required Guid ReagentClientId { get; set; }

    public required double Quantity { get; set; }

    public bool Scalable { get; set; }

    public double ScalableFactor { get; set; } = 1.0;
}

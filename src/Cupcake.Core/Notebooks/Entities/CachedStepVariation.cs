namespace Cupcake.Core.Notebooks.Entities;

public sealed class CachedStepVariation
{
    public required long ServerId { get; set; }

    public required long StepServerId { get; set; }

    public long? SessionServerId { get; set; }

    public required string VariationDescription { get; set; }

    public required int VariationDuration { get; set; }
}

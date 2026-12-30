namespace Cupcake.Core.Networking.Dtos;

public sealed record AdvancedAutofillRequest
{
    public required IReadOnlyList<int> TemplateSamples { get; init; }

    public required int TargetSampleCount { get; init; }

    public required IReadOnlyList<AutofillVariationSpec> Variations { get; init; }

    public required AutofillFillStrategy FillStrategy { get; init; }
}

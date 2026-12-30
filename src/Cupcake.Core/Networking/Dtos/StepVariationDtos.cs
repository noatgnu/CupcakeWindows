namespace Cupcake.Core.Networking.Dtos;

public sealed record StepVariationDto
{
    public required long Id { get; init; }

    public required long Step { get; init; }

    public long? Session { get; init; }

    public required string VariationDescription { get; init; }

    public required int VariationDuration { get; init; }
}

public sealed record CreateStepVariationRequest
{
    public required long Step { get; init; }

    public long? Session { get; init; }

    public required string VariationDescription { get; init; }

    public required int VariationDuration { get; init; }
}

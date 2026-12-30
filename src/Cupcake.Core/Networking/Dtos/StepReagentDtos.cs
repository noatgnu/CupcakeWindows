namespace Cupcake.Core.Networking.Dtos;

public sealed record StepReagentDto
{
    public required long Id { get; init; }

    public required long Step { get; init; }

    public required ReagentDto Reagent { get; init; }

    public required double Quantity { get; init; }

    public required bool Scalable { get; init; }

    public required double ScalableFactor { get; init; }
}

public sealed record CreateReagentRequest
{
    public required string Name { get; init; }

    public required string Unit { get; init; }
}

public sealed record CreateStepReagentRequest
{
    public required long Step { get; init; }

    public required long ReagentId { get; init; }

    public required double Quantity { get; init; }

    public required bool Scalable { get; init; }

    public required double ScalableFactor { get; init; }
}

public sealed record UpdateStepReagentRequest
{
    public required double Quantity { get; init; }

    public required bool Scalable { get; init; }

    public required double ScalableFactor { get; init; }
}

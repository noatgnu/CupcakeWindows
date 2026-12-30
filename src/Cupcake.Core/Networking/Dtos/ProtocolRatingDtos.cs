namespace Cupcake.Core.Networking.Dtos;

public sealed record ProtocolRatingDto
{
    public required long Id { get; init; }

    public required long Protocol { get; init; }

    public required int ComplexityRating { get; init; }

    public required int DurationRating { get; init; }
}

public sealed record RateProtocolRequest
{
    public required long Protocol { get; init; }

    public required int ComplexityRating { get; init; }

    public required int DurationRating { get; init; }
}

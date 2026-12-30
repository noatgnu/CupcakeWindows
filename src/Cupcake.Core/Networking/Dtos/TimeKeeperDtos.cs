namespace Cupcake.Core.Networking.Dtos;

public sealed record TimeKeeperDto
{
    public required long Id { get; init; }

    public required long Session { get; init; }

    public long? Step { get; init; }

    public required bool Started { get; init; }

    public string? StartTime { get; init; }

    public required int CurrentDuration { get; init; }

    public required int OriginalDuration { get; init; }

    public long? User { get; init; }

    public string? UserUsername { get; init; }
}

public sealed record CreateTimeKeeperRequest
{
    public required long Session { get; init; }

    public long? Step { get; init; }

    public required int CurrentDuration { get; init; }

    public required int OriginalDuration { get; init; }
}

public sealed record TimeKeeperActionResponse
{
    public required TimeKeeperDto TimeKeeper { get; init; }
}

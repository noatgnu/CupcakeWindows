namespace Cupcake.Core.Auth;

public sealed record KnownInstance
{
    public required Guid Id { get; init; }

    public required string Label { get; init; }

    public required Uri BaseUrl { get; init; }

    public IReadOnlyList<KnownUser> Users { get; init; } = [];
}

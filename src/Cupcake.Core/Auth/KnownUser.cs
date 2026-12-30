namespace Cupcake.Core.Auth;

public sealed record KnownUser
{
    public required long Id { get; init; }

    public required string Username { get; init; }

    public required string DisplayName { get; init; }

    public required DateTimeOffset LastSignedInAt { get; init; }
}

namespace Cupcake.Core.Auth;

public sealed record KnownInstance
{
    public required Guid Id { get; init; }

    public required string Label { get; init; }

    public required Uri BaseUrl { get; init; }

    public string? LastUsername { get; init; }

    public DateTimeOffset? LastSignedInAt { get; init; }

    public AuthUserDto? User { get; init; }
}

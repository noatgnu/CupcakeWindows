using Cupcake.Core.Networking.Json;

namespace Cupcake.Core.Networking.Dtos;

public sealed record SessionDto
{
    public required long Id { get; init; }

    public required string UniqueId { get; init; }

    public string? Name { get; init; }

    public required bool Enabled { get; init; }

    public string? StartedAt { get; init; }

    public string? EndedAt { get; init; }

    public bool? IsRunning { get; init; }

    public string? Status { get; init; }

    [DefaultIfNull]
    public IReadOnlyList<long> Protocols { get; init; } = [];

    public IReadOnlyList<long>? Projects { get; init; }

    public string? CreatedAt { get; init; }

    public long? Owner { get; init; }

    public string? OwnerUsername { get; init; }

    [DefaultIfNull]
    public IReadOnlyList<long> Editors { get; init; } = [];

    [DefaultIfNull]
    public IReadOnlyList<string> EditorsUsernames { get; init; } = [];

    [DefaultIfNull]
    public IReadOnlyList<long> Viewers { get; init; } = [];

    [DefaultIfNull]
    public IReadOnlyList<string> ViewersUsernames { get; init; } = [];
}

public sealed record UpdateSessionAccessRequest
{
    public required IReadOnlyList<long> Editors { get; init; }

    public required IReadOnlyList<long> Viewers { get; init; }
}

public sealed record CreateSessionRequest
{
    public required string Name { get; init; }

    public bool Enabled { get; init; } = true;

    public IReadOnlyList<long> Protocols { get; init; } = [];

    public IReadOnlyList<long>? Projects { get; init; }
}

public sealed record UpdateSessionRequest
{
    public required string Name { get; init; }

    public required bool Enabled { get; init; }

    public IReadOnlyList<long>? Projects { get; init; }
}

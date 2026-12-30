namespace Cupcake.Core.Networking.Dtos;

public sealed record TranscriptionTermDto
{
    public required long Id { get; init; }

    public required string Text { get; init; }

    public string? SpokenForm { get; init; }

    public required string Scope { get; init; }

    public long? Project { get; init; }

    public long? Protocol { get; init; }

    public bool? CanEdit { get; init; }

    public string? CreatedAt { get; init; }
}

public sealed record CreateTranscriptionTermRequest
{
    public required string Text { get; init; }

    public required string SpokenForm { get; init; }

    public required string Scope { get; init; }

    public long? Project { get; init; }

    public long? Protocol { get; init; }
}

public sealed record UpdateTranscriptionTermRequest
{
    public required string Text { get; init; }

    public required string SpokenForm { get; init; }
}

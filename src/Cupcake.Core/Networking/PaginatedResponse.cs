namespace Cupcake.Core.Networking;

public sealed record PaginatedResponse<TItem>
{
    public required int Count { get; init; }

    public string? Next { get; init; }

    public string? Previous { get; init; }

    public required IReadOnlyList<TItem> Results { get; init; }
}

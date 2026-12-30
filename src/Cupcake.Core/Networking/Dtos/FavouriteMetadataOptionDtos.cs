namespace Cupcake.Core.Networking.Dtos;

public sealed record FavouriteMetadataOptionDto
{
    public required long Id { get; init; }

    public required string Name { get; init; }

    public required string Type { get; init; }

    public string? Value { get; init; }

    public string? DisplayValue { get; init; }

    public string? UserUsername { get; init; }

    public string? LabGroupName { get; init; }

    public bool IsGlobal { get; init; }
}

public sealed record CreateFavouriteMetadataOptionRequest
{
    public required string Name { get; init; }

    public required string Type { get; init; }

    public required string Value { get; init; }

    public string? DisplayValue { get; init; }

    public long? User { get; init; }

    public long? LabGroup { get; init; }

    public bool IsGlobal { get; init; }
}

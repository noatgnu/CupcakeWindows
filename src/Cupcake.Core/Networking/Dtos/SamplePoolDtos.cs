namespace Cupcake.Core.Networking.Dtos;

public sealed record SamplePoolDto
{
    public required long Id { get; init; }

    public required string PoolName { get; init; }

    public string? PoolDescription { get; init; }

    public required IReadOnlyList<int> PooledOnlySamples { get; init; }

    public required IReadOnlyList<int> PooledAndIndependentSamples { get; init; }

    public required bool IsReference { get; init; }

    public string? SdrfValue { get; init; }

    public required long MetadataTable { get; init; }

    public int? TotalSamples { get; init; }

    public IReadOnlyList<MetadataColumnDto>? MetadataColumns { get; init; }
}

public sealed record CreateSamplePoolRequest
{
    public required long MetadataTable { get; init; }

    public required string PoolName { get; init; }

    public string? PoolDescription { get; init; }

    public required IReadOnlyList<int> PooledOnlySamples { get; init; }

    public required IReadOnlyList<int> PooledAndIndependentSamples { get; init; }

    public required bool IsReference { get; init; }
}

public sealed record UpdateSamplePoolRequest
{
    public required string PoolName { get; init; }

    public string? PoolDescription { get; init; }

    public required IReadOnlyList<int> PooledOnlySamples { get; init; }

    public required IReadOnlyList<int> PooledAndIndependentSamples { get; init; }

    public required bool IsReference { get; init; }
}

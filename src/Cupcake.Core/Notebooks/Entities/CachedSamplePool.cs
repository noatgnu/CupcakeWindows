namespace Cupcake.Core.Notebooks.Entities;

public sealed class CachedSamplePool
{
    public required long ServerId { get; set; }

    public required long MetadataTableServerId { get; set; }

    public required string PoolName { get; set; }

    public string? PoolDescription { get; set; }

    public List<int> PooledOnlySamples { get; set; } = [];

    public List<int> PooledAndIndependentSamples { get; set; } = [];

    public bool IsReference { get; set; }

    public string? SdrfValue { get; set; }

    public int TotalSamples { get; set; }
}

namespace Cupcake.Core.Notebooks.Entities;

public sealed class CachedMetadataTable : IServerKeyed
{
    public required long ServerId { get; set; }

    public required string Name { get; set; }

    public string? TableDescription { get; set; }

    public int SampleCount { get; set; }

    public string Version { get; set; } = "1.0";

    public string? OwnerUsername { get; set; }

    public string? LabGroupName { get; set; }

    public bool IsPublished { get; set; }

    public bool IsLocked { get; set; }

    public bool CanEdit { get; set; }

    public Guid? InstrumentJobClientId { get; set; }
}

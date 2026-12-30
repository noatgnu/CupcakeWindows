namespace Cupcake.Core.Notebooks.Entities;

public sealed class CachedFavouriteMetadataOption : IServerLinked
{
    public Guid ClientId { get; set; } = Guid.NewGuid();

    public long? ServerId { get; set; }

    public required string Name { get; set; }

    public required string Type { get; set; }

    public string? Value { get; set; }

    public string? DisplayValue { get; set; }

    public long? UserId { get; set; }

    public string? UserUsername { get; set; }

    public long? LabGroupId { get; set; }

    public string? LabGroupName { get; set; }

    public bool IsGlobal { get; set; }

    public bool PendingDeletion { get; set; }
}

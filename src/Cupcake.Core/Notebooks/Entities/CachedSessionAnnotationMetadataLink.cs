namespace Cupcake.Core.Notebooks.Entities;

public sealed class CachedSessionAnnotationMetadataLink
{
    public required Guid SessionAnnotationClientId { get; set; }

    public required long MetadataTableServerId { get; set; }
}

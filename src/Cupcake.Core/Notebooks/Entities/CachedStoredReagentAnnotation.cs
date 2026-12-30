namespace Cupcake.Core.Notebooks.Entities;

public sealed class CachedStoredReagentAnnotation : IServerKeyed
{
    public required long ServerId { get; set; }

    public required long StoredReagentServerId { get; set; }

    public required long FolderServerId { get; set; }

    public required string FolderName { get; set; }

    public required string AnnotationText { get; set; }

    public required string AnnotationType { get; set; }

    public bool Scratched { get; set; }
}

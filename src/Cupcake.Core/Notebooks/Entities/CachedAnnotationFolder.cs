namespace Cupcake.Core.Notebooks.Entities;

public sealed class CachedAnnotationFolder : IServerKeyed
{
    public required long ServerId { get; set; }

    public required string FolderName { get; set; }

    public long? ParentFolderServerId { get; set; }

    public long? SessionServerId { get; set; }

    public int ChildFoldersCount { get; set; }

    public int AnnotationsCount { get; set; }

    public bool CanEdit { get; set; }

    public bool CanDelete { get; set; }
}

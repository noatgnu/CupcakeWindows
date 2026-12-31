using System.Text.Json.Serialization;

namespace Cupcake.Core.Networking.Dtos;

public sealed record AnnotationFolderDto
{
    public required long Id { get; init; }

    public required string FolderName { get; init; }

    public long? ParentFolder { get; init; }

    public string? FullPath { get; init; }

    public int? ChildFoldersCount { get; init; }

    public int? AnnotationsCount { get; init; }

    public required bool CanEdit { get; init; }

    public required bool CanDelete { get; init; }

    public long? Owner { get; init; }

    public string? OwnerName { get; init; }
}

public sealed record AnnotationSummaryDto
{
    public required long Id { get; init; }

    public required string Annotation { get; init; }

    public required string AnnotationType { get; init; }

    public long? Folder { get; init; }

    public required bool Transcribed { get; init; }

    public string? Transcription { get; init; }

    public string? Language { get; init; }

    public string? Translation { get; init; }

    public long? Owner { get; init; }

    public string? OwnerName { get; init; }
}

public sealed record FolderChildrenResponse
{
    public required IReadOnlyList<AnnotationFolderDto> Folders { get; init; }

    public required IReadOnlyList<AnnotationSummaryDto> Annotations { get; init; }
}

public sealed record SessionAnnotationFolderDto
{
    public required long Id { get; init; }

    public required long Session { get; init; }

    public required long Folder { get; init; }
}

public sealed record CreateAnnotationFolderRequest
{
    public required string FolderName { get; init; }

    public long? ParentFolder { get; init; }
}

public sealed record AttachSessionAnnotationFolderRequest
{
    public required long Session { get; init; }

    public required long Folder { get; init; }
}

public sealed record CreateFolderAnnotationRequest
{
    public required string Annotation { get; init; }

    public string AnnotationType { get; init; } = "text";

    public required long Folder { get; init; }
}

public sealed record RenameAnnotationFolderRequest
{
    public required string FolderName { get; init; }
}

public sealed record MoveAnnotationFolderRequest
{
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public long? ParentFolder { get; init; }
}

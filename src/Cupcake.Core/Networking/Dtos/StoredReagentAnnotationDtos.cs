namespace Cupcake.Core.Networking.Dtos;

public sealed record StoredReagentAnnotationDto
{
    public required long Id { get; init; }

    public required long StoredReagent { get; init; }

    public required long Folder { get; init; }

    public string? FolderName { get; init; }

    public required string AnnotationText { get; init; }

    public required string AnnotationType { get; init; }

    public required bool Scratched { get; init; }

    public long? AnnotationOwner { get; init; }

    public string? AnnotationOwnerUsername { get; init; }
}

public sealed record CreateStoredReagentAnnotationRequest
{
    public required long StoredReagent { get; init; }

    public required long Folder { get; init; }

    public required AnnotationDataRequest AnnotationData { get; init; }
}

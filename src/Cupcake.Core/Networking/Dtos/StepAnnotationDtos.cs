using Cupcake.Core.Networking.Json;

namespace Cupcake.Core.Networking.Dtos;

public sealed record StepAnnotationDto
{
    public required long Id { get; init; }

    public required long Session { get; init; }

    public required long Step { get; init; }

    public required long Annotation { get; init; }

    public required string AnnotationText { get; init; }

    public required string AnnotationType { get; init; }

    public required int Order { get; init; }

    [DefaultIfNull]
    public bool Scratched { get; init; } = false;

    public string? FileUrl { get; init; }

    public string? Transcription { get; init; }

    public string? Language { get; init; }

    public string? Translation { get; init; }

    [DefaultIfNull]
    public string CreatedAt { get; init; } = "";

    public long? AnnotationOwner { get; init; }

    public string? AnnotationOwnerUsername { get; init; }
}

public sealed record AnnotationDataRequest
{
    public string AnnotationType { get; init; } = "text";

    public required string Annotation { get; init; }

    public bool AutoTranscribe { get; init; }
}

public sealed record CreateStepAnnotationRequest
{
    public required long Session { get; init; }

    public required long Step { get; init; }

    public required AnnotationDataRequest AnnotationData { get; init; }
}

public sealed record AnnotationChunkedUploadResponse
{
    public long? AnnotationId { get; init; }

    public long? StepAnnotationId { get; init; }

    public long? SessionAnnotationId { get; init; }

    public string? Message { get; init; }

    public string? Warning { get; init; }
}

public sealed record UpdateStepAnnotationTranscriptionRequest
{
    public string? Transcription { get; init; }

    public string? Language { get; init; }

    public string? Translation { get; init; }
}

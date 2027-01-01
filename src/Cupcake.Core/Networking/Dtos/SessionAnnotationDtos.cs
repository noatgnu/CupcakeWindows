using Cupcake.Core.Networking.Json;

namespace Cupcake.Core.Networking.Dtos;

public sealed record SessionAnnotationDto
{
    public required long Id { get; init; }

    public required long Session { get; init; }

    public long? Annotation { get; init; }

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

    public long? MetadataTableId { get; init; }

    public string? MetadataTableName { get; init; }
}

public sealed record UpdateSessionAnnotationTranscriptionRequest
{
    public string? Transcription { get; init; }

    public string? Language { get; init; }

    public string? Translation { get; init; }
}

public sealed record UpdateAnnotationScratchedRequest
{
    public required bool Scratched { get; init; }
}

public sealed record CreateSessionTextAnnotationRequest
{
    public required long Session { get; init; }

    public required int Order { get; init; }

    public required TextAnnotationData AnnotationData { get; init; }

    public sealed record TextAnnotationData
    {
        public required string Annotation { get; init; }

        public required string AnnotationType { get; init; }

        public required bool AutoTranscribe { get; init; }
    }
}

public sealed record AddSessionAnnotationColumnRequest
{
    public required string Name { get; init; }

    public string Type { get; init; } = "characteristics";

    public required string Value { get; init; }
}

public sealed record SessionAnnotationColumnAddedResponse
{
    public required MetadataColumnDto Column { get; init; }
}

public sealed record SessionAnnotationColumnValueRequest
{
    public required string Value { get; init; }
}

public sealed record SessionAnnotationMessageResponse
{
    public string? Message { get; init; }
}

namespace Cupcake.Core.Networking.Dtos;

public sealed record InstrumentJobAnnotationDto
{
    public required long Id { get; init; }

    public required long InstrumentJob { get; init; }

    public string? AnnotationText { get; init; }

    public string? AnnotationType { get; init; }

    public required string Role { get; init; }

    public required int Order { get; init; }

    public long? Annotation { get; init; }

    public string? AnnotationUser { get; init; }

    public bool? Transcribed { get; init; }

    public string? Transcription { get; init; }

    public string? Language { get; init; }

    public string? Translation { get; init; }

    public bool? Scratched { get; init; }

    public string? FileUrl { get; init; }

    public bool? CanEdit { get; init; }

    public bool? CanDelete { get; init; }

    public string? CreatedAt { get; init; }
}

public sealed record InstrumentJobNoteUploadResponse
{
    public long? AnnotationId { get; init; }

    public long? InstrumentJobAnnotationId { get; init; }

    public string? Message { get; init; }

    public string? Warning { get; init; }

    public string? Error { get; init; }
}

public sealed record UpdateInstrumentJobNoteTranscriptionRequest
{
    public required TranscriptionFields AnnotationData { get; init; }

    public sealed record TranscriptionFields
    {
        public string? Transcription { get; init; }

        public string? Language { get; init; }

        public string? Translation { get; init; }
    }
}

public sealed record CreateInstrumentJobAnnotationRequest
{
    public required long InstrumentJob { get; init; }

    public required AnnotationDataRequest AnnotationData { get; init; }

    public string Role { get; init; } = "staff";
}

public sealed record InstrumentUsageJobAnnotationDto
{
    public required long Id { get; init; }

    public required long InstrumentJobAnnotation { get; init; }

    public required long InstrumentUsage { get; init; }
}

public sealed record CreateInstrumentUsageJobAnnotationRequest
{
    public required long InstrumentJobAnnotation { get; init; }

    public required long InstrumentUsage { get; init; }
}

public sealed record InstrumentUsageStepAnnotationDto
{
    public required long Id { get; init; }

    public required long StepAnnotation { get; init; }

    public required long InstrumentUsage { get; init; }
}

public sealed record CreateInstrumentUsageStepAnnotationRequest
{
    public required long StepAnnotation { get; init; }

    public required long InstrumentUsage { get; init; }
}

public sealed record CreateInstrumentJobNoteRequest
{
    public required long InstrumentJob { get; init; }

    public required AnnotationDataRequest AnnotationData { get; init; }

    public string? Role { get; init; }
}

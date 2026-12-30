using Cupcake.Core.Networking;

namespace Cupcake.Core.Notebooks.Entities;

public sealed class CachedStepAnnotation : IAnnotation
{
    public Guid ClientId { get; set; } = Guid.NewGuid();

    public long? ServerId { get; set; }

    public required Guid SessionClientId { get; set; }

    public required Guid StepClientId { get; set; }

    public required string AnnotationText { get; set; }

    public string AnnotationType { get; set; } = "text";

    public int Order { get; set; }

    public string? Transcription { get; set; }

    public string? Language { get; set; }

    public string? Translation { get; set; }

    public string? PendingFileName { get; set; }

    public bool Scratched { get; set; }

    public long? InstrumentUsageServerId { get; set; }

    public string CreatedAt { get; set; } = ApiDate.Format(DateTimeOffset.UtcNow);
}

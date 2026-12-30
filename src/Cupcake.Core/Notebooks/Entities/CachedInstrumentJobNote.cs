using Cupcake.Core.Networking;

namespace Cupcake.Core.Notebooks.Entities;

public sealed class CachedInstrumentJobNote : IAnnotation
{
    public Guid ClientId { get; set; } = Guid.NewGuid();

    public long? ServerId { get; set; }

    public long? AnnotationServerId { get; set; }

    public required Guid InstrumentJobClientId { get; set; }

    public required string AnnotationText { get; set; }

    public string AnnotationType { get; set; } = "text";

    public string Role { get; set; } = "user";

    public int Order { get; set; }

    public string? AuthorUsername { get; set; }

    public string? Transcription { get; set; }

    public string? Language { get; set; }

    public string? Translation { get; set; }

    public bool Transcribed { get; set; }

    public string? PendingFileName { get; set; }

    public bool HasFile { get; set; }

    public bool Scratched { get; set; }

    public bool CanEdit { get; set; } = true;

    public bool CanDelete { get; set; } = true;

    public string CreatedAt { get; set; } = ApiDate.Format(DateTimeOffset.UtcNow);
}

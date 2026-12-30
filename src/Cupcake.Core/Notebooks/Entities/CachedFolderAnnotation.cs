namespace Cupcake.Core.Notebooks.Entities;

public sealed class CachedFolderAnnotation : IServerKeyed
{
    public required long ServerId { get; set; }

    public required long FolderServerId { get; set; }

    public required string AnnotationText { get; set; }

    public string AnnotationType { get; set; } = "text";

    public bool Transcribed { get; set; }

    public string? Transcription { get; set; }

    public string? Language { get; set; }

    public string? Translation { get; set; }
}

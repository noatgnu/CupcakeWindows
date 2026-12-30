namespace Cupcake.Core.Notebooks.Entities;

public interface IAnnotation : IServerLinked
{
    string AnnotationType { get; }

    string? Transcription { get; }

    string? Language { get; }

    string? Translation { get; }

    string? PendingFileName { get; set; }
}

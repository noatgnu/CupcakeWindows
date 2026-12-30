namespace Cupcake.Core.Notebooks.Entities;

public sealed class CachedTranscriptionJob
{
    public required Guid AnnotationClientId { get; set; }

    public required string AudioFileName { get; set; }

    public required string LanguageCode { get; set; }

    public required string EngineKind { get; set; }

    public required string VocabularyJson { get; set; }

    public required string SpokenFormsJson { get; set; }

    public required bool TranslateToEnglish { get; set; }

    public required double ClipDurationSeconds { get; set; }

    public TranscriptionJobState State { get; set; }

    public int Attempts { get; set; }

    public string? LastError { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

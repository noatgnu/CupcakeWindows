namespace Cupcake.Core.Notebooks.Entities;

public sealed class CachedTranscriptionTerm : IServerLinked
{
    public Guid ClientId { get; set; } = Guid.NewGuid();

    public long? ServerId { get; set; }

    public required string Text { get; set; }

    public string SpokenForm { get; set; } = "";

    public TranscriptionTermScope Scope { get; set; }

    public Guid? ProjectClientId { get; set; }

    public long? ProjectServerId { get; set; }

    public Guid? ProtocolClientId { get; set; }

    public long? ProtocolServerId { get; set; }

    public bool CanEdit { get; set; } = true;

    public bool PendingDeletion { get; set; }

    public bool PendingUpdate { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

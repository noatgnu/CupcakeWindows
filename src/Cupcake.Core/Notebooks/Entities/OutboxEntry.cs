namespace Cupcake.Core.Notebooks.Entities;

public sealed class OutboxEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public required OutboxOperationType OperationType { get; set; }

    public required string PayloadJson { get; set; }

    public required Guid RelatedClientId { get; set; }

    public OutboxEntryStatus Status { get; set; }

    public int RetryCount { get; set; }

    public string? LastError { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public int Sequence { get; set; }
}

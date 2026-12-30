namespace Cupcake.Core.Sync;

public enum OutboxOutcomeKind
{
    Sent,
    Waiting,
    Rejected,
}

public readonly record struct OutboxOutcome(OutboxOutcomeKind Kind, string? Reason = null);

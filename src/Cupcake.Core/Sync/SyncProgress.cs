namespace Cupcake.Core.Sync;

public enum SyncDirection
{
    Push,
    Pull,
}

public sealed record SyncProgress(SyncDirection Direction, string Label);

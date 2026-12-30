namespace Cupcake.Core.Notebooks.Entities;

public sealed class CachedReagentSubscription
{
    public required long StoredReagentServerId { get; set; }

    public required long ServerId { get; set; }

    public required bool NotifyOnLowStock { get; set; }

    public required bool NotifyOnExpiry { get; set; }
}

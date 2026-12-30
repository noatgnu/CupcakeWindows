namespace Cupcake.Core.Networking.Dtos;

public sealed record ReagentSubscriptionDto
{
    public required long Id { get; init; }

    public required long User { get; init; }

    public required long StoredReagent { get; init; }

    public required bool NotifyOnLowStock { get; init; }

    public required bool NotifyOnExpiry { get; init; }
}

public sealed record CreateReagentSubscriptionRequest
{
    public required long User { get; init; }

    public required long StoredReagent { get; init; }

    public required bool NotifyOnLowStock { get; init; }

    public required bool NotifyOnExpiry { get; init; }
}

public sealed record UpdateReagentSubscriptionRequest
{
    public required bool NotifyOnLowStock { get; init; }

    public required bool NotifyOnExpiry { get; init; }
}

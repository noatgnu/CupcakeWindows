namespace Cupcake.Core.Networking.Dtos;

public abstract record SystemNotificationTarget
{
    private SystemNotificationTarget()
    {
    }

    public sealed record Instrument(long ServerId) : SystemNotificationTarget;

    public sealed record StoredReagent(long ServerId) : SystemNotificationTarget;
}

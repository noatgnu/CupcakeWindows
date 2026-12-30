using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Browsing.Records;

public sealed class NotificationBrowser(BrowseSource source) : RecordBrowser(source)
{
    private const int Unread = 1;
    private const string Explanation = "Maintenance, booking and reagent alerts from the server. Messages from other people aren't shown.";
    private IReadOnlyList<SystemNotificationDto>? notifications;

    public override string Name => "Notifications";

    public override string SearchHint => "Search notifications";

    public override RowList<BrowseFilter> Filters => Source.Sync is null ? [] : [new BrowseFilter("Show", ["All", "Unread"])];

    public override bool ReadsFromServer => true;

    public bool HasUnread => notifications?.Any(notification => !notification.IsRead) == true;

    public override async Task<BrowseResult> ListAsync(BrowseQuery query, CancellationToken cancellationToken = default)
    {
        if (Source.Sync is not { } sync)
        {
            return new BrowseResult([], "No Notifications", "Notifications come from a server. Sign in to see them.");
        }

        if (notifications is null || query.Refetches)
        {
            notifications = await sync.Notifications.FetchAsync(cancellationToken).ConfigureAwait(false);
        }

        if (notifications is not { } fetched)
        {
            return new BrowseResult([], "Notifications Unavailable", "This server doesn't have notifications turned on.");
        }

        var reagents = await Source.ReadAsync(
            (context, _) => ReagentsAsync(context, fetched, cancellationToken), cancellationToken).ConfigureAwait(false);
        var onlyUnread = query.Filter(0) == Unread;
        return new BrowseResult(
            [
                .. fetched
                    .Where(notification => (!onlyUnread || !notification.IsRead) && query.Matches(notification.Title, notification.Message))
                    .Select(notification => new BrowseRow(notification.Id, notification.Title, notification.Target switch
                    {
                        SystemNotificationTarget.Instrument(var id) => new RecordLink.Instrument(id),
                        SystemNotificationTarget.StoredReagent(var id) when reagents.TryGetValue(id, out var clientId) =>
                            new RecordLink.StoredReagent(clientId),
                        _ => null,
                    })
                    {
                        Details =
                        [
                            notification.Message,
                            .. notification.CreatedDate is { } date ? new[] { Source.Moments.Relative(date) } : [],
                        ],
                        Badges = notification.Priority switch
                        {
                            "urgent" => [new Badge("Urgent", BadgeTone.Critical)],
                            "high" => [new Badge("High", BadgeTone.Caution)],
                            _ => [],
                        },
                        IsUnread = !notification.IsRead,
                    }),
            ],
            onlyUnread ? "No unread notifications." : "No notifications yet.",
            Explanation);
    }

    public override async Task OpenedAsync(BrowseRow row, CancellationToken cancellationToken = default)
    {
        if (notifications?.FirstOrDefault(notification => notification.Id == row.Id) is { IsRead: false } unread)
        {
            await MarkReadAsync(unread, cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task MarkAllReadAsync(CancellationToken cancellationToken = default)
    {
        foreach (var unread in (notifications ?? []).Where(notification => !notification.IsRead).ToList())
        {
            await MarkReadAsync(unread, cancellationToken).ConfigureAwait(false);
        }
    }

    private static Task<Dictionary<long, Guid>> ReagentsAsync(
        NotebookContext context, IReadOnlyList<SystemNotificationDto> notifications, CancellationToken cancellationToken)
    {
        var ids = notifications.Select(notification => notification.Target)
            .OfType<SystemNotificationTarget.StoredReagent>()
            .Select(target => (long?)target.ServerId)
            .ToList();
        return context.StoredReagents
            .Where(row => ids.Contains(row.ServerId))
            .ToDictionaryAsync(row => row.ServerId!.Value, row => row.ClientId, cancellationToken);
    }

    private async Task MarkReadAsync(SystemNotificationDto unread, CancellationToken cancellationToken)
    {
        await Source.Sync!.Notifications.MarkReadAsync(unread, cancellationToken).ConfigureAwait(false);
        notifications = [.. notifications!.Select(notification => notification.Id == unread.Id ? notification.MarkedRead() : notification)];
    }
}

using System.Net;
using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;

namespace Cupcake.Core.Sync;

public sealed class SystemNotifications
{
    private readonly ApiClient client;

    internal SystemNotifications(ApiClient client)
    {
        this.client = client;
    }

    public event Action? UnreadCountChanged;

    public int? UnreadCount { get; private set; }

    public async Task<IReadOnlyList<SystemNotificationDto>?> FetchAsync(CancellationToken cancellationToken = default)
    {
        var notifications = await FetchAsync("notifications/", cancellationToken).ConfigureAwait(false);
        SetUnread(notifications?.Count(notification => !notification.IsRead));
        return notifications;
    }

    public async Task MarkReadAsync(SystemNotificationDto notification, CancellationToken cancellationToken = default)
    {
        await client.SendNoContentAsync(
            HttpMethod.Post, $"notifications/{Uri.EscapeDataString(notification.Id)}/mark_read/", cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        SetUnread(UnreadCount is { } count ? Math.Max(count - 1, 0) : null);
    }

    internal async Task CountUnreadAsync(CancellationToken cancellationToken)
    {
        try
        {
            SetUnread((await FetchAsync("notifications/unread/", cancellationToken).ConfigureAwait(false))?.Count);
        }
        catch (ApiException)
        {
        }
    }

    private async Task<IReadOnlyList<SystemNotificationDto>?> FetchAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            var page = await client.GetAsync<PaginatedResponse<SystemNotificationDto>>(
                path, [new("system_only", "true"), new("limit", "100")], cancellationToken: cancellationToken).ConfigureAwait(false);
            return
            [
                .. page.Results
                    .Where(notification => notification.Sender is null)
                    .OrderByDescending(notification => notification.CreatedDate ?? DateTimeOffset.MinValue),
            ];
        }
        catch (ApiHttpException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    private void SetUnread(int? count)
    {
        if (UnreadCount != count)
        {
            UnreadCount = count;
            UnreadCountChanged?.Invoke();
        }
    }
}

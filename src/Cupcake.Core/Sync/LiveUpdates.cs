using System.Net.WebSockets;
using Cupcake.Core.Networking;

namespace Cupcake.Core.Sync;

public sealed class LiveUpdates
{
    private static readonly TimeSpan RetryPause = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan KeepAlive = TimeSpan.FromSeconds(20);
    private readonly LiveChannel notifications;
    private readonly LiveChannel timers;

    internal LiveUpdates(ApiClient client, LiveConnector? connect = null, TimeSpan? retryPause = null)
    {
        notifications = new LiveChannel(client, LiveTopic.Notifications, connect ?? ConnectAsync, retryPause ?? RetryPause);
        timers = new LiveChannel(client, LiveTopic.Timers, connect ?? ConnectAsync, retryPause ?? RetryPause);
    }

    public IDisposable Subscribe(LiveTopic topic, Action<LiveEvent> handler) => ChannelOf(topic).Subscribe(handler);

    internal void Publish(LiveTopic topic, LiveEvent change) => ChannelOf(topic).Publish(change);

    internal Task StopAsync() => Task.WhenAll(notifications.StopAsync(), timers.StopAsync());

    internal void Resume()
    {
        notifications.Resume();
        timers.Resume();
    }

    private static async Task<WebSocket> ConnectAsync(Uri address, string origin, CancellationToken cancellationToken)
    {
        var socket = new ClientWebSocket();
        try
        {
            socket.Options.SetRequestHeader("Origin", origin);
            socket.Options.KeepAliveInterval = KeepAlive;
            socket.Options.KeepAliveTimeout = KeepAlive;
            await socket.ConnectAsync(address, cancellationToken).ConfigureAwait(false);
            return socket;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    private LiveChannel ChannelOf(LiveTopic topic) => topic == LiveTopic.Timers ? timers : notifications;
}

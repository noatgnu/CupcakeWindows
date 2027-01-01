using System.Net.WebSockets;
using System.Text;
using Cupcake.Core.Networking;

namespace Cupcake.Core.Sync;

public delegate Task<WebSocket> LiveConnector(Uri address, string origin, CancellationToken cancellationToken);

internal sealed class LiveChannel
{
    private const int BufferSize = 16 * 1024;
    private const string TaskSubscription = """{"type":"subscribe","subscription_type":"async_task_updates"}""";
    private readonly ApiClient client;
    private readonly LiveTopic topic;
    private readonly LiveConnector connect;
    private readonly TimeSpan retryPause;
    private readonly Lock changing = new();
    private Subscription[] subscriptions = [];
    private CancellationTokenSource? running;
    private Task listening = Task.CompletedTask;
    private bool isStopped;

    public LiveChannel(ApiClient client, LiveTopic topic, LiveConnector connect, TimeSpan retryPause)
    {
        this.client = client;
        this.topic = topic;
        this.connect = connect;
        this.retryPause = retryPause;
        client.ForceOfflineChanged += Update;
    }

    public IDisposable Subscribe(Action<LiveEvent> handler)
    {
        var subscription = new Subscription(this, handler);
        lock (changing)
        {
            subscriptions = [.. subscriptions, subscription];
        }

        Update();
        return subscription;
    }

    public void Publish(LiveEvent change)
    {
        foreach (var subscription in subscriptions)
        {
            subscription.Handler(change);
        }
    }

    public Task StopAsync()
    {
        lock (changing)
        {
            isStopped = true;
        }

        Update();
        return listening;
    }

    public void Resume()
    {
        lock (changing)
        {
            isStopped = false;
        }

        Update();
    }

    private void End(Subscription ended)
    {
        lock (changing)
        {
            subscriptions = [.. subscriptions.Where(known => known != ended)];
        }

        Update();
    }

    private void Update()
    {
        lock (changing)
        {
            var isNeeded = subscriptions.Length > 0 && !isStopped && !client.ForceOffline;
            if (isNeeded && running is null)
            {
                running = new CancellationTokenSource();
                var token = running.Token;
                var earlier = listening;
                listening = Task.Run(() => ListenAsync(earlier, token), CancellationToken.None);
            }
            else if (!isNeeded && running is not null)
            {
                running.Cancel();
                running = null;
            }
        }
    }

    private async Task ListenAsync(Task earlier, CancellationToken cancellationToken)
    {
        await earlier.ConfigureAwait(false);
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                using var socket = await connect(Address(), client.BaseUrl.GetLeftPart(UriPartial.Authority), cancellationToken).ConfigureAwait(false);
                if (topic == LiveTopic.Notifications)
                {
                    await socket.SendAsync(
                        Encoding.UTF8.GetBytes(TaskSubscription), WebSocketMessageType.Text, endOfMessage: true, cancellationToken)
                        .ConfigureAwait(false);
                }

                await ReceiveAsync(socket, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is WebSocketException or HttpRequestException or IOException or OperationCanceledException)
            {
            }

            await Task.Delay(retryPause, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private async Task ReceiveAsync(WebSocket socket, CancellationToken cancellationToken)
    {
        var buffer = new byte[BufferSize];
        using var message = new MemoryStream();
        while (true)
        {
            var part = await socket.ReceiveAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (part.MessageType == WebSocketMessageType.Close)
            {
                return;
            }

            message.Write(buffer, 0, part.Count);
            if (!part.EndOfMessage)
            {
                continue;
            }

            var text = Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length);
            message.SetLength(0);
            if (LiveEvent.Read(topic, text) is { } change)
            {
                Publish(change);
            }
        }
    }

    private Uri Address() => new UriBuilder(client.BaseUrl)
    {
        Scheme = client.BaseUrl.Scheme == Uri.UriSchemeHttps ? Uri.UriSchemeWss : Uri.UriSchemeWs,
        Path = topic == LiveTopic.Timers ? "/ws/ccrv/timekeepers/" : "/ws/ccc/notifications/",
        Query = $"token={Uri.EscapeDataString(client.Token ?? "")}",
    }.Uri;

    private sealed class Subscription(LiveChannel channel, Action<LiveEvent> handler) : IDisposable
    {
        public Action<LiveEvent> Handler => handler;

        public void Dispose() => channel.End(this);
    }
}

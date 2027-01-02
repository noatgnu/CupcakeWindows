using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;

namespace Cupcake.Core.Sync;

internal delegate Task<string> StartServerTask(SyncConnection connection, CancellationToken cancellationToken);

internal sealed class ServerTaskSync(SyncConnection connection, MetadataColumnSync columns, LiveUpdates live)
{
    private const string Listed = "100";
    private const string FallbackName = "download";
    private readonly Lock changing = new();
    private readonly Dictionary<string, StartedTask> started = [];
    private readonly HashSet<string> finishedEarly = [];
    private IDisposable? watching;
    private int starting;

    public event Action<Func<CancellationToken, Task>>? WorkFound;

    public bool CanRetry(string taskId)
    {
        lock (changing)
        {
            return started.ContainsKey(taskId);
        }
    }

    public string? ChangeTo(long tableId)
    {
        lock (changing)
        {
            return started.Values.FirstOrDefault(task => task.TableId == tableId && task.IsChanging)?.Change;
        }
    }

    public Task<string> StartAsync(long tableId, string? change, StartServerTask start, CancellationToken cancellationToken) =>
        StartAsync(new StartedTask(tableId, change, start, change is not null), cancellationToken);

    public Task<string> StartAsync(StartServerTask start, CancellationToken cancellationToken) =>
        StartAsync(0, change: null, start, cancellationToken);

    public async Task RetryAsync(string taskId, CancellationToken cancellationToken)
    {
        StartedTask? task;
        lock (changing)
        {
            task = started.GetValueOrDefault(taskId);
        }

        if (task is null)
        {
            throw new SyncException("Cupcake no longer knows what this task did. Start it again from where you started it.");
        }

        await StartAsync(task with { IsChanging = task.Change is not null }, cancellationToken).ConfigureAwait(false);
        lock (changing)
        {
            started.Remove(taskId);
        }
    }

    public async Task<PaginatedResponse<AsyncTaskDto>> ListAsync(CancellationToken cancellationToken)
    {
        List<string> watched;
        lock (changing)
        {
            watched = [.. started.Where(task => task.Value.IsChanging).Select(task => task.Key)];
        }

        var page = await connection.Client.GetAsync<PaginatedResponse<AsyncTaskDto>>(
            "async-tasks/", [new("limit", Listed)], cancellationToken: cancellationToken).ConfigureAwait(false);
        foreach (var id in watched.Where(id => page.Results.FirstOrDefault(row => row.Id == id) is not { IsTerminal: false }))
        {
            await SettleAsync(id, cancellationToken).ConfigureAwait(false);
        }

        return page;
    }

    public Task<TableValidationTaskDto> ReadAsync(string taskId, CancellationToken cancellationToken) =>
        connection.GetAsync<TableValidationTaskDto>($"async-tasks/{taskId}/", cancellationToken);

    public async Task SettleAsync(string id, CancellationToken cancellationToken)
    {
        StartedTask? task;
        lock (changing)
        {
            task = started.GetValueOrDefault(id);
        }

        if (task is not { IsChanging: true })
        {
            return;
        }

        await columns.RefreshTableAsync(task.TableId, null, cancellationToken).ConfigureAwait(false);
        await columns.RefreshPoolsAsync(task.TableId, cancellationToken).ConfigureAwait(false);
        lock (changing)
        {
            if (started.ContainsKey(id))
            {
                started[id] = task with { IsChanging = false };
            }
        }

        StopWatching();
        live.Publish(LiveTopic.Notifications, new LiveEvent.TableChanged(task.TableId));
    }

    public Task RemoveAsync(string taskId, CancellationToken cancellationToken) =>
        connection.DeleteAsync($"async-tasks/{taskId}/cancel/", cancellationToken);

    public Task ClearAsync(CancellationToken cancellationToken) =>
        connection.DeleteAsync("async-tasks/cleanup_completed/", cancellationToken);

    public async Task<DownloadedFile> DownloadAsync(string taskId, CancellationToken cancellationToken)
    {
        var reply = await connection.GetAsync<AsyncTaskDownloadUrlResponse>($"async-tasks/{taskId}/download_url/", cancellationToken)
            .ConfigureAwait(false);
        if (!Uri.TryCreate(connection.Client.BaseUrl, reply.DownloadUrl, out var url))
        {
            throw new SyncException("The server has no file for this task.");
        }

        var file = DownloadedFile.Create(reply.Filename is { Length: > 0 } name ? name : FallbackName);
        try
        {
            if (await connection.Client.DownloadFileAsync(url, file.Path, cancellationToken: cancellationToken).ConfigureAwait(false) == 0)
            {
                throw new SyncException("The server sent an empty file.");
            }

            return file;
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    private async Task<string> StartAsync(StartedTask task, CancellationToken cancellationToken)
    {
        lock (changing)
        {
            starting++;
            if (task.IsChanging)
            {
                watching ??= live.Subscribe(LiveTopic.Notifications, Notice);
            }
        }

        string? id = null;
        var isFinished = false;
        try
        {
            id = await task.Start(connection, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            lock (changing)
            {
                starting--;
                if (id is not null)
                {
                    started[id] = task;
                    isFinished = task.IsChanging && finishedEarly.Contains(id);
                }

                if (starting == 0)
                {
                    finishedEarly.Clear();
                }
            }

            StopWatching();
        }

        if (isFinished)
        {
            WorkFound?.Invoke(token => SettleAsync(id, token));
        }

        return id;
    }

    private void Notice(LiveEvent change)
    {
        if (change is LiveEvent.Connected)
        {
            WorkFound?.Invoke(ListAsync);
            return;
        }

        if (change is not LiveEvent.TaskChanged { TaskId: var id, Status: "SUCCESS" or "FAILURE" or "CANCELLED" })
        {
            return;
        }

        lock (changing)
        {
            if (!started.TryGetValue(id, out var task))
            {
                if (starting > 0)
                {
                    finishedEarly.Add(id);
                }

                return;
            }

            if (!task.IsChanging)
            {
                return;
            }
        }

        WorkFound?.Invoke(token => SettleAsync(id, token));
    }

    private void StopWatching()
    {
        IDisposable? ended = null;
        lock (changing)
        {
            if (starting == 0 && !started.Values.Any(task => task.IsChanging))
            {
                (ended, watching) = (watching, null);
            }
        }

        ended?.Dispose();
    }

    private sealed record StartedTask(long TableId, string? Change, StartServerTask Start, bool IsChanging);
}

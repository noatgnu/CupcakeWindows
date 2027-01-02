using Cupcake.Core.Networking;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Sync;

public sealed class NotebookSync
{
    private readonly SyncConnection connection;
    private readonly SyncServices services;
    private readonly OutboxReplay replay;
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly Lock runLock = new();
    private CancellationTokenSource stopping = new();
    private Task? fullSync;

    public NotebookSync(
        ApiClient client,
        Notebook notebook,
        AttachSdrfHandler? attachHandler = null,
        LiveConnector? connect = null,
        TimeSpan? retryPause = null)
    {
        Live = new LiveUpdates(client, connect, retryPause);
        connection = new SyncConnection(client, notebook);
        Changes = new OutboxChanges(notebook, attachHandler);
        services = new SyncServices(connection, Live, Changes.NotifyAsync);
        Records = new RecordRefresh(connection, services);
        Notifications = new SystemNotifications(client);
        replay = new OutboxReplay(connection, services, Changes);
    }

    public event Action<SyncProgress?>? ProgressChanged;

    public OutboxChanges Changes { get; }

    public RecordRefresh Records { get; }

    public LiveUpdates Live { get; }

    public SystemNotifications Notifications { get; }

    public Task ReplayOutboxAsync() => RunAsync(token => replay.RunAsync(Report, token));

    public Task SyncAllAsync()
    {
        lock (runLock)
        {
            if (fullSync is null or { IsCompleted: true })
            {
                fullSync = RunAsync(PushAndPullAsync);
            }

            return fullSync;
        }
    }

    internal Task WithoutSendingAsync(Func<Task> work, CancellationToken cancellationToken) =>
        connection.WithoutSendingAsync(work, cancellationToken);

    internal Task SaveAsync(Func<NotebookContext, Task> change, CancellationToken cancellationToken) =>
        connection.SaveAsync(change, cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, ConflictComparison>> CompareConflictsAsync(bool isOnline) =>
        await services.Columns.CompareAsync(await Changes.ListAsync(stopping.Token).ConfigureAwait(false), isOnline, stopping.Token)
            .ConfigureAwait(false);

    public async Task UseServerAsync(Guid entryId)
    {
        using var context = connection.Notebook.CreateContext();
        var entry = await context.OutboxEntries.FindAsync([entryId], stopping.Token).ConfigureAwait(false);
        if (entry is null || !MetadataEdit.IsEdit(entry))
        {
            return;
        }

        await services.Columns.TakeServerValuesAsync(entryId, MetadataEdit.From(entry), stopping.Token).ConfigureAwait(false);
        await Changes.DiscardAsync(entryId, stopping.Token).ConfigureAwait(false);
    }

    public async Task StopAsync()
    {
        await stopping.CancelAsync().ConfigureAwait(false);
        await Live.StopAsync().ConfigureAwait(false);
        await Records.StopAsync().ConfigureAwait(false);
        await gate.WaitAsync().ConfigureAwait(false);
        gate.Release();
    }

    public void Resume()
    {
        stopping = new CancellationTokenSource();
        Records.Resume();
        Live.Resume();
    }

    private void Report(SyncProgress? progress) => ProgressChanged?.Invoke(progress);

    private async Task RunAsync(Func<CancellationToken, Task> work)
    {
        var token = stopping.Token;
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            await Task.Run(() => work(token), token).ConfigureAwait(false);
        }
        finally
        {
            Report(null);
            gate.Release();
        }
    }

    private async Task PushAndPullAsync(CancellationToken cancellationToken)
    {
        await replay.RunAsync(Report, cancellationToken).ConfigureAwait(false);
        try
        {
            foreach (var (label, pull) in services.Pulls)
            {
                Report(new SyncProgress(SyncDirection.Pull, $"Pulling {label}…"));
                await pull(cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            await Notifications.CountUnreadAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}

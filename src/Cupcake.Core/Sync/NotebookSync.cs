using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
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

    public NotebookSync(ApiClient client, Notebook notebook, AttachSdrfHandler? attachHandler = null)
    {
        connection = new SyncConnection(client, notebook);
        Changes = new OutboxChanges(notebook, attachHandler);
        services = new SyncServices(connection, Changes.NotifyAsync);
        replay = new OutboxReplay(connection, services, Changes);
    }

    public event Action<SyncProgress?>? ProgressChanged;

    public OutboxChanges Changes { get; }

    public int? UnreadNotifications { get; private set; }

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

    public async Task UseServerAsync(Guid entryId)
    {
        using var context = connection.Notebook.CreateContext();
        var entry = await context.OutboxEntries.FindAsync([entryId], stopping.Token).ConfigureAwait(false);
        if (entry is null || !MetadataEdit.IsEdit(entry))
        {
            return;
        }

        var edit = MetadataEdit.From(entry);
        await services.Columns.RefreshAsync(edit.ColumnServerId, edit.TableServerId, stopping.Token).ConfigureAwait(false);
        await Changes.DiscardAsync(entryId, stopping.Token).ConfigureAwait(false);
    }

    public async Task StopAsync()
    {
        await stopping.CancelAsync().ConfigureAwait(false);
        await gate.WaitAsync().ConfigureAwait(false);
        gate.Release();
    }

    public void Resume() => stopping = new CancellationTokenSource();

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
            await CountNotificationsAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task CountNotificationsAsync(CancellationToken cancellationToken)
    {
        try
        {
            var page = await connection.Client.GetAsync<PaginatedResponse<SystemNotificationDto>>(
                "notifications/unread/",
                [new("system_only", "true"), new("limit", "100")],
                cancellationToken: cancellationToken).ConfigureAwait(false);
            UnreadNotifications = page.Results.Count(notification => notification.Sender is null);
        }
        catch (ApiHttpException exception) when (exception.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            UnreadNotifications = null;
        }
        catch (ApiException)
        {
        }
    }
}

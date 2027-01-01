using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Metadata;
using Cupcake.Core.Metadata.Documents;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Reference;
using Cupcake.Core.Storage;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Browsing;

public sealed class BrowseSource(Notebook notebook, NotebookSync? sync, Func<bool> worksOffline, TimeProvider clock, ViewPreferences? preferences = null, SdrfDocuments? documents = null, ReferenceStore? reference = null)
{
    public Favourites Favourites => field ??= new Favourites(this);

    public Moments Moments { get; } = new(clock);

    public NotebookSync? Sync { get; } = sync;

    public ViewPreferences? Preferences { get; } = preferences;

    public SdrfDocuments? Documents { get; } = documents;

    internal OfflineTerms OfflineTerms { get; } = new(reference);

    internal int ColumnTemplateChanges { get; set; }

    internal int MetadataTableChanges { get; set; }

    public bool IsConnected => Sync is not null && !worksOffline();

    public Task<string> NoteFileAsync(NoteFile file, CancellationToken cancellationToken = default) =>
        Sync?.Records.NoteFileAsync(file.Kind, file.ClientId, cancellationToken)
        ?? NoteFiles.OpenSavedAsync(notebook, file.Kind, file.ClientId, cancellationToken);

    internal string? WebAddress
    {
        get
        {
            if (Sync is null)
            {
                return null;
            }

            var address = Sync.Records.ServerAddress;
            var path = address.AbsolutePath.TrimEnd('/');
            var suffix = new[] { "/api/v1", "/api" }.FirstOrDefault(end => path.EndsWith(end, StringComparison.OrdinalIgnoreCase)) ?? "";
            return $"{address.GetLeftPart(UriPartial.Authority)}{path[..^suffix.Length].TrimEnd('/')}";
        }
    }

    internal TimeProvider Clock { get; } = clock;

    internal PendingAttachments Attachments { get; } = new(notebook.Paths);

    internal IEnumerable<Badge> SyncState(long? serverId) =>
        serverId is null ? [new Badge(Sync is null ? "Local only" : "Pending sync", BadgeTone.Caution)] : [];

    internal Task<long?> ServerIdAsync<TRow>(Guid clientId, CancellationToken cancellationToken)
        where TRow : class, IServerLinked => ReadAsync(
        async (context, _) =>
        {
            var row = await context.RequireAsync<TRow>(clientId, cancellationToken).ConfigureAwait(false);
            return Sync is null ? null : row.ServerId;
        },
        cancellationToken);

    internal Task WriteAsync(Func<NotebookContext, Task> change, CancellationToken cancellationToken) => Task.Run(
        async () =>
        {
            if (Sync is not null)
            {
                await Sync.SaveAsync(change, cancellationToken).ConfigureAwait(false);
                return;
            }

            using var context = notebook.CreateContext();
            await change(context).ConfigureAwait(false);
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        },
        cancellationToken);

    internal async Task ChangeAsync<TRow>(Guid clientId, Action<TRow> change, ServerEdit send, CancellationToken cancellationToken)
        where TRow : class, IServerLinked
    {
        var saved = false;
        await WriteAsync(
            async context =>
            {
                var row = await context.RequireAsync<TRow>(clientId, cancellationToken).ConfigureAwait(false);
                if (row.ServerId is null || Sync is null)
                {
                    change(row);
                    saved = true;
                }
            },
            cancellationToken).ConfigureAwait(false);
        if (!saved)
        {
            await OnServerAsync(send, cancellationToken).ConfigureAwait(false);
        }
    }

    internal async Task RemoveAsync<TRow>(
        Guid clientId, string path, Func<NotebookContext, Task<IReadOnlyList<string>>> remove, CancellationToken cancellationToken)
        where TRow : class, IServerLinked
    {
        IReadOnlyList<string> files = [];
        var id = await ServerIdAsync<TRow>(clientId, cancellationToken).ConfigureAwait(false);
        if (id is null && Sync is { } sync)
        {
            await sync.WithoutSendingAsync(
                async () =>
                {
                    id = await ServerIdAsync<TRow>(clientId, cancellationToken).ConfigureAwait(false);
                    if (id is null)
                    {
                        await RemoveHereAsync().ConfigureAwait(false);
                    }
                },
                cancellationToken).ConfigureAwait(false);
        }
        else if (id is null)
        {
            await RemoveHereAsync().ConfigureAwait(false);
        }

        if (id is not null)
        {
            await OnServerAsync((connection, _, running) => connection.DeleteAsync($"{path}/{id}/", running), cancellationToken).ConfigureAwait(false);
            await RemoveHereAsync().ConfigureAwait(false);
        }

        foreach (var file in files)
        {
            Attachments.Remove(file);
        }

        Task RemoveHereAsync() =>
            WriteAsync(async context => files = await remove(context).ConfigureAwait(false), cancellationToken);
    }

    internal Task SendLaterAsync(NotebookContext context, OutboxOperationType operation, Guid clientId, CancellationToken cancellationToken) =>
        Sync is null ? Task.CompletedTask : context.EnqueueAsync(operation, clientId, cancellationToken);

    internal Task OnServerAsync(ServerEdit edit, CancellationToken cancellationToken) =>
        Sync?.Records.EditAsync(edit, cancellationToken) ?? throw new SyncException("Sign in to a server to do this.");

    internal Task<T> ReadAsync<T>(Func<NotebookContext, Viewer, Task<T>> read, CancellationToken cancellationToken) => Task.Run(
        async () =>
        {
            using var context = notebook.CreateContext();
            context.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
            return await read(context, await Viewer.LoadAsync(context, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
        },
        cancellationToken);
}

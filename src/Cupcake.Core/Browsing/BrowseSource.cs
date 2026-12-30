using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Browsing;

public sealed class BrowseSource(Notebook notebook, NotebookSync? sync, Func<bool> worksOffline, TimeProvider clock)
{
    public Moments Moments { get; } = new(clock);

    public NotebookSync? Sync { get; } = sync;

    public bool IsConnected => Sync is not null && !worksOffline();

    public Task<string> NoteFileAsync(NoteFile file, CancellationToken cancellationToken = default) =>
        Sync?.Records.NoteFileAsync(file.Kind, file.ClientId, cancellationToken)
        ?? NoteFiles.OpenSavedAsync(notebook, file.Kind, file.ClientId, cancellationToken);

    internal IEnumerable<Badge> SyncState(long? serverId) =>
        Sync is not null && serverId is null ? [new Badge("Pending sync", BadgeTone.Caution)] : [];

    internal Task<T> ReadAsync<T>(Func<NotebookContext, Viewer, Task<T>> read, CancellationToken cancellationToken) => Task.Run(
        async () =>
        {
            using var context = notebook.CreateContext();
            context.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
            return await read(context, await Viewer.LoadAsync(context, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
        },
        cancellationToken);
}

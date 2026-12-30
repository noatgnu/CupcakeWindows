using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Browsing.Records;

internal sealed class FolderPage(BrowseSource source, long serverId) : RecordPage(source)
{
    public static LinkItem LinkTo(CachedAnnotationFolder folder) => new(folder.FolderName, new RecordLink.Folder(folder.ServerId))
    {
        Detail = $"{Quantities.Count(folder.ChildFoldersCount, "folder")}, {Quantities.Count(folder.AnnotationsCount, "note")}",
    };

    public override Task RefreshAsync(DetailChoices choices, bool includesNotes, CancellationToken cancellationToken = default) =>
        Source.Sync?.Records.FolderAsync(serverId, cancellationToken) ?? Task.CompletedTask;

    private protected override async Task<DetailPage?> ReadAsync(
        NotebookContext context, Viewer viewer, DetailChoices choices, CancellationToken cancellationToken)
    {
        if (await context.AnnotationFolders.FirstOrDefaultAsync(row => row.ServerId == serverId, cancellationToken).ConfigureAwait(false)
            is not { } folder)
        {
            return null;
        }

        var folders = await context.AnnotationFolders
            .Where(row => row.ParentFolderServerId == serverId)
            .OrderBy(row => row.FolderName)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var notes = await context.FolderAnnotations
            .Where(row => row.FolderServerId == serverId)
            .OrderBy(row => row.ServerId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return new DetailPage(
            folder.FolderName,
            [
                .. folders.Count > 0 ? new[] { new DetailSection("Folders", [.. folders.Select(LinkTo)]) } : [],
                new DetailSection("Notes", [.. notes.Select(NoteItems.From)]) { EmptyMessage = "No notes on this computer." },
            ]);
    }
}

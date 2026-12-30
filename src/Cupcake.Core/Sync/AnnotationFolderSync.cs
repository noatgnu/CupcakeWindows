using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Sync;

internal sealed class AnnotationFolderSync(SyncConnection connection)
{
    public async Task RefreshSessionAsync(long sessionServerId, CancellationToken cancellationToken)
    {
        var links = await connection.GetAllAsync<SessionAnnotationFolderDto>(
            "session-annotation-folders/", "session", sessionServerId, cancellationToken).ConfigureAwait(false);
        var folders = new List<AnnotationFolderDto>();
        foreach (var link in links)
        {
            try
            {
                folders.Add(await connection.GetAsync<AnnotationFolderDto>($"annotation-folders/{link.Folder}/", cancellationToken)
                    .ConfigureAwait(false));
            }
            catch (ApiHttpException)
            {
            }
        }

        var linked = links.Select(link => link.Folder).ToList();
        await connection.SaveAsync(
            async context =>
            {
                foreach (var gone in await context.AnnotationFolders
                    .Where(row => row.SessionServerId == sessionServerId && !linked.Contains(row.ServerId))
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false))
                {
                    context.Remove(gone);
                }

                await StoreAsync(context, folders, null, sessionServerId, cancellationToken).ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(false);
    }

    public async Task RefreshFolderAsync(long folderServerId, CancellationToken cancellationToken)
    {
        var children = await connection.GetAsync<FolderChildrenResponse>($"annotation-folders/{folderServerId}/children/", cancellationToken)
            .ConfigureAwait(false);
        var folders = children.Folders.Select(dto => dto.Id).ToList();
        var notes = children.Annotations.Select(dto => dto.Id).ToList();
        await connection.SaveAsync(
            async context =>
            {
                context.RemoveRange(await context.AnnotationFolders
                    .Where(row => row.ParentFolderServerId == folderServerId && !folders.Contains(row.ServerId))
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false));
                context.RemoveRange(await context.FolderAnnotations
                    .Where(row => row.FolderServerId == folderServerId && !notes.Contains(row.ServerId))
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false));
                await StoreAsync(context, children.Folders, folderServerId, null, cancellationToken).ConfigureAwait(false);
                await StoreNotesAsync(context, folderServerId, children.Annotations, cancellationToken).ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(false);
    }

    private static async Task StoreAsync(
        NotebookContext context, IReadOnlyList<AnnotationFolderDto> folders, long? parent, long? session, CancellationToken cancellationToken)
    {
        await context.UpsertKeyedAsync(
            folders,
            dto => dto.Id,
            dto => new CachedAnnotationFolder { ServerId = dto.Id, FolderName = dto.FolderName },
            (row, dto) =>
            {
                row.FolderName = dto.FolderName;
                row.ParentFolderServerId = parent ?? dto.ParentFolder;
                row.SessionServerId = session ?? row.SessionServerId;
                row.ChildFoldersCount = dto.ChildFoldersCount ?? 0;
                row.AnnotationsCount = dto.AnnotationsCount ?? 0;
                row.CanEdit = dto.CanEdit;
                row.CanDelete = dto.CanDelete;
            },
            cancellationToken).ConfigureAwait(false);
        await context.RecordAuthorsAsync(
            RecordAuthorKind.AnnotationFolder, folders, dto => (dto.Id, dto.Owner, dto.OwnerName), cancellationToken).ConfigureAwait(false);
    }

    private static async Task StoreNotesAsync(
        NotebookContext context, long folder, IReadOnlyList<AnnotationSummaryDto> notes, CancellationToken cancellationToken)
    {
        await context.UpsertKeyedAsync(
            notes,
            dto => dto.Id,
            dto => new CachedFolderAnnotation { ServerId = dto.Id, FolderServerId = folder, AnnotationText = dto.Annotation },
            (row, dto) =>
            {
                row.FolderServerId = folder;
                row.AnnotationText = dto.Annotation;
                row.AnnotationType = dto.AnnotationType;
                row.Transcribed = dto.Transcribed;
                row.Transcription = dto.Transcription;
                row.Language = dto.Language;
                row.Translation = dto.Translation;
            },
            cancellationToken).ConfigureAwait(false);
        await context.RecordAuthorsAsync(
            RecordAuthorKind.FolderAnnotation, notes, dto => (dto.Id, dto.Owner, dto.OwnerName), cancellationToken).ConfigureAwait(false);
    }
}

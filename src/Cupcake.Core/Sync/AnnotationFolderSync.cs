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

    public static async Task CreateAsync(
        SyncConnection connection, string name, long? sessionServerId, long? parentServerId, CancellationToken cancellationToken)
    {
        var folder = await connection.PostAsync<CreateAnnotationFolderRequest, AnnotationFolderDto>(
            "annotation-folders/",
            new CreateAnnotationFolderRequest { FolderName = name, ParentFolder = parentServerId },
            cancellationToken).ConfigureAwait(false);
        if (sessionServerId is { } session)
        {
            await ShowInSessionAsync(connection, session, folder.Id, cancellationToken).ConfigureAwait(false);
        }

        await connection.SaveAsync(
            context => StoreAsync(context, [folder], parentServerId, sessionServerId, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    public static async Task RenameAsync(SyncConnection connection, long serverId, string name, CancellationToken cancellationToken)
    {
        var folder = await connection.PatchAsync<RenameAnnotationFolderRequest, AnnotationFolderDto>(
            $"annotation-folders/{serverId}/", new RenameAnnotationFolderRequest { FolderName = name }, cancellationToken).ConfigureAwait(false);
        await connection.SaveAsync(
            context => StoreAsync(context, [folder], null, null, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    public static async Task MoveAsync(
        SyncConnection connection, long serverId, long sessionServerId, long? parentServerId, CancellationToken cancellationToken)
    {
        var links = (await connection.GetAllAsync<SessionAnnotationFolderDto>(
            "session-annotation-folders/", "session", sessionServerId, cancellationToken).ConfigureAwait(false))
            .Where(link => link.Folder == serverId)
            .ToList();
        if (parentServerId is null && links.Count == 0)
        {
            await ShowInSessionAsync(connection, sessionServerId, serverId, cancellationToken).ConfigureAwait(false);
        }

        await connection.PatchAsync<MoveAnnotationFolderRequest, AnnotationFolderDto>(
            $"annotation-folders/{serverId}/", new MoveAnnotationFolderRequest { ParentFolder = parentServerId }, cancellationToken)
            .ConfigureAwait(false);
        foreach (var link in parentServerId is null ? [] : links)
        {
            await connection.DeleteAsync($"session-annotation-folders/{link.Id}/", cancellationToken).ConfigureAwait(false);
        }

        await new AnnotationFolderSync(connection).RefreshTreeAsync(sessionServerId, cancellationToken).ConfigureAwait(false);
    }

    public static async Task RemoveTreeAsync(NotebookContext context, long serverId, CancellationToken cancellationToken)
    {
        var folders = await context.AnnotationFolders.ToListAsync(cancellationToken).ConfigureAwait(false);
        HashSet<long> removed = [serverId];
        while (folders.Where(row => row.ParentFolderServerId is { } parent && removed.Contains(parent) && !removed.Contains(row.ServerId))
            .Select(row => row.ServerId).ToList() is { Count: > 0 } children)
        {
            removed.UnionWith(children);
        }

        context.RemoveRange(folders.Where(row => removed.Contains(row.ServerId)));
        var ids = removed.ToList();
        context.RemoveRange(await context.FolderAnnotations
            .Where(row => ids.Contains(row.FolderServerId)).ToListAsync(cancellationToken).ConfigureAwait(false));
    }

    public async Task RefreshTreeAsync(long sessionServerId, CancellationToken cancellationToken)
    {
        await RefreshSessionAsync(sessionServerId, cancellationToken).ConfigureAwait(false);
        var seen = new HashSet<long>();
        var waiting = new Queue<long>(await connection.ReadAsync(context => context.AnnotationFolders
            .Where(row => row.SessionServerId == sessionServerId)
            .Select(row => row.ServerId)
            .ToListAsync(cancellationToken)).ConfigureAwait(false));
        while (waiting.TryDequeue(out var folder))
        {
            if (!seen.Add(folder))
            {
                continue;
            }

            await RefreshFolderAsync(folder, cancellationToken).ConfigureAwait(false);
            foreach (var child in await connection.ReadAsync(context => context.AnnotationFolders
                .Where(row => row.ParentFolderServerId == folder)
                .Select(row => row.ServerId)
                .ToListAsync(cancellationToken)).ConfigureAwait(false))
            {
                waiting.Enqueue(child);
            }
        }
    }

    private static Task ShowInSessionAsync(SyncConnection connection, long session, long folder, CancellationToken cancellationToken) =>
        connection.PostAsync<AttachSessionAnnotationFolderRequest, SessionAnnotationFolderDto>(
            "session-annotation-folders/",
            new AttachSessionAnnotationFolderRequest { Session = session, Folder = folder },
            cancellationToken);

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

    internal static async Task StoreNotesAsync(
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

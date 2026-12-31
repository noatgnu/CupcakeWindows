using System.Globalization;
using Cupcake.Core.Browsing;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Editing;

internal sealed class FolderForms(BrowseSource source)
{
    private const string Name = "name";
    private const string Destination = "destination";
    private const string Note = "note";
    private const string Top = "top";

    public EditForm New(RecordEdit.NewFolder edit) => new()
    {
        Title = "New Folder",
        SubmitLabel = "Create",
        Fields = [new TextField(Name, "Folder name") { IsRequired = true }],
        Submit = (values, token) => OnServerAsync(
            (connection, running) => AnnotationFolderSync.CreateAsync(
                connection, values.Text(Name), edit.SessionServerId, edit.ParentServerId, running),
            token),
    };

    public async Task<EditForm> RenameAsync(long serverId, CancellationToken cancellationToken)
    {
        var folder = await source.ReadAsync(
            (context, _) => context.AnnotationFolders.FirstOrDefaultAsync(row => row.ServerId == serverId, cancellationToken), cancellationToken)
            .ConfigureAwait(false) ?? throw new SyncException(RowQueries.MissingRow);
        return new EditForm
        {
            Title = "Rename Folder",
            SubmitLabel = "Rename",
            Fields = [new TextField(Name, "Folder name", folder.FolderName) { IsRequired = true }],
            Submit = (values, token) => OnServerAsync(
                (connection, running) => AnnotationFolderSync.RenameAsync(connection, serverId, values.Text(Name), running), token),
        };
    }

    public async Task<EditForm> MoveAsync(RecordEdit.MoveFolder edit, CancellationToken cancellationToken)
    {
        await source.OnServerAsync(
            (connection, _, running) => new AnnotationFolderSync(connection).RefreshTreeAsync(edit.SessionServerId, running), cancellationToken)
            .ConfigureAwait(false);
        var folders = await source.ReadAsync(
            (context, _) => context.AnnotationFolders.ToListAsync(cancellationToken), cancellationToken).ConfigureAwait(false);
        var moving = folders.Find(row => row.ServerId == edit.ServerId) ?? throw new SyncException(RowQueries.MissingRow);
        return new EditForm
        {
            Title = $"Move {moving.FolderName}",
            SubmitLabel = "Move",
            Fields =
            [
                new ChoiceField(Destination, "Move to", [new FormOption(Top, "Session"), .. Options(null, "")]) { IsRequired = true },
            ],
            Submit = (values, token) => OnServerAsync(
                (connection, running) => AnnotationFolderSync.MoveAsync(
                    connection,
                    edit.ServerId,
                    edit.SessionServerId,
                    values.Text(Destination) is not Top and var id ? long.Parse(id, CultureInfo.InvariantCulture) : null,
                    running),
                token),
        };

        IEnumerable<FormOption> Options(CachedAnnotationFolder? parent, string path) => folders
            .Where(row => row.ServerId != edit.ServerId
                && (parent is null
                    ? row.ParentFolderServerId is null && row.SessionServerId == edit.SessionServerId
                    : row.ParentFolderServerId == parent.ServerId))
            .OrderBy(row => row.FolderName, StringComparer.CurrentCultureIgnoreCase)
            .SelectMany(row => Options(row, $"{path}{row.FolderName} > ")
                .Prepend(new FormOption(row.ServerId.ToString(CultureInfo.InvariantCulture), path + row.FolderName)));
    }

    public EditForm AddNote(long folderServerId) => new()
    {
        Title = "New Note",
        SubmitLabel = "Save",
        Fields = [new TextField(Note, "Note") { IsRequired = true, IsMultiline = true }],
        Submit = (values, token) => OnServerAsync(
            async (connection, running) =>
            {
                var dto = await connection.PostAsync<CreateFolderAnnotationRequest, AnnotationSummaryDto>(
                    "annotations/",
                    new CreateFolderAnnotationRequest { Annotation = values.Text(Note), Folder = folderServerId },
                    running).ConfigureAwait(false);
                await connection.SaveAsync(
                    context => AnnotationFolderSync.StoreNotesAsync(context, folderServerId, [dto], running), running).ConfigureAwait(false);
            },
            token),
    };

    public EditForm Delete(long serverId) => new()
    {
        Title = "Delete Folder?",
        Message = "The folders and notes inside it are deleted too. This can't be undone.",
        SubmitLabel = "Delete",
        IsDestructive = true,
        Submit = async (_, token) =>
        {
            await OnServerAsync(
                async (connection, running) =>
                {
                    await connection.DeleteAsync($"annotation-folders/{serverId}/", running).ConfigureAwait(false);
                    await connection.SaveAsync(
                        context => AnnotationFolderSync.RemoveTreeAsync(context, serverId, running), running).ConfigureAwait(false);
                },
                token).ConfigureAwait(false);
            return new EditResult(ClosesRecord: true);
        },
    };

    private async Task<EditResult> OnServerAsync(Func<SyncConnection, CancellationToken, Task> edit, CancellationToken cancellationToken)
    {
        await source.OnServerAsync((connection, _, running) => edit(connection, running), cancellationToken).ConfigureAwait(false);
        return new EditResult();
    }
}

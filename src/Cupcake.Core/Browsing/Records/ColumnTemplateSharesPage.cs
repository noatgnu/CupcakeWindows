using Cupcake.Core.Editing;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;

namespace Cupcake.Core.Browsing.Records;

internal sealed class ColumnTemplateSharesPage(BrowseSource source, long templateId, string name) : NotebookPage(source)
{
    private IReadOnlyList<MetadataColumnTemplateShareDto>? shares;

    public override Task RefreshAsync(DetailChoices choices, bool includesNotes, CancellationToken cancellationToken = default) =>
        Source.OnServerAsync(
            async (connection, _, running) => shares = await connection.GetAllAsync<MetadataColumnTemplateShareDto>(
                "template-shares/", "template_id", templateId, running).ConfigureAwait(false),
            cancellationToken);

    private protected override Task<DetailPage?> ReadAsync(
        NotebookContext context, Viewer viewer, DetailChoices choices, CancellationToken cancellationToken) =>
        Task.FromResult<DetailPage?>(new DetailPage(
            $"Share “{name}”",
            [
                new DetailSection("Shared With", [.. (shares ?? []).Select(Entry)])
                {
                    EmptyMessage = shares is null ? "This is shown when Cupcake can reach the server." : "Not shared with anyone yet.",
                    Edits = [new EditOption("Add Person", new RecordEdit.ShareColumnTemplate(templateId)) { IsPrimary = true }],
                },
            ]));

    private EntryItem Entry(MetadataColumnTemplateShareDto share) => new(share.UserUsername, ColumnTemplateForms.PermissionOf(share.PermissionLevel))
    {
        Edits =
        [
            new EditOption("Change Permission", new RecordEdit.ChangeColumnTemplateShare(templateId, share.User, share.UserUsername, share.PermissionLevel))
            {
                IsPrimary = true,
            },
            new EditOption("Stop Sharing", new RecordEdit.RemoveColumnTemplateShare(templateId, share.User, share.UserUsername)) { IsDestructive = true },
        ],
    };
}

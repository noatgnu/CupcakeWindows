using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;

namespace Cupcake.Core.Browsing.Records;

internal sealed class ColumnTemplateGroupPage(BrowseSource source, string columnName, string columnType) : NotebookPage(source)
{
    private IReadOnlyList<MetadataColumnTemplateDto>? templates;

    public override Task RefreshAsync(DetailChoices choices, bool includesNotes, CancellationToken cancellationToken = default) =>
        Source.OnServerAsync(
            async (connection, _, running) => templates =
            [
                .. (await connection.Client.GetAllAsync<MetadataColumnTemplateDto>(
                    "column-templates/", [new("search", columnName)], cancellationToken: running).ConfigureAwait(false))
                    .Where(template => template.ColumnName == columnName && template.ColumnType == columnType),
            ],
            cancellationToken);

    private protected override Task<DetailPage?> ReadAsync(
        NotebookContext context, Viewer viewer, DetailChoices choices, CancellationToken cancellationToken) =>
        Task.FromResult<DetailPage?>(new DetailPage(
            columnName,
            [
                new DetailSection("Templates", [.. (templates ?? []).Select(ColumnTemplateRows.Entry)])
                {
                    EmptyMessage = templates is null ? "Column templates are shown when Cupcake can reach the server." : "No templates for this column.",
                },
            ]));
}

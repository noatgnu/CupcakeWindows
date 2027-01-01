using Cupcake.Core.Editing;
using Cupcake.Core.Notebooks;

namespace Cupcake.Core.Browsing.Records;

internal sealed class FavouritesPage(BrowseSource source) : NotebookPage(source)
{
    public override Favourites? Favourites => Source.Favourites;

    public override Task RefreshAsync(DetailChoices choices, bool includesNotes, CancellationToken cancellationToken = default) =>
        Source.Favourites.RefreshAsync(null, cancellationToken);

    private protected override async Task<DetailPage?> ReadAsync(
        NotebookContext context, Viewer viewer, DetailChoices choices, CancellationToken cancellationToken)
    {
        var grouped = new List<Favourite>();
        foreach (var group in await Source.Favourites.GroupsAsync(cancellationToken).ConfigureAwait(false))
        {
            grouped.AddRange(await ListAsync(FavouriteScope.LabGroup, group.ServerId).ConfigureAwait(false));
        }

        DetailSection[] sections =
        [
            Section("Personal", await ListAsync(FavouriteScope.Personal).ConfigureAwait(false)),
            Section("Lab Group", grouped),
            Section("Global", await ListAsync(FavouriteScope.Global).ConfigureAwait(false)),
        ];
        return new DetailPage(
            "My Favourites",
            sections.Any(section => section.Items.Count > 0)
                ? [.. sections.Where(section => section.Items.Count > 0)]
                : [new DetailSection("Favourites", []) { EmptyMessage = "No favourites yet." }]);

        Task<IReadOnlyList<Favourite>> ListAsync(FavouriteScope scope, long? group = null) =>
            Source.Favourites.ListAsync(scope, group, null, cancellationToken);
    }

    private static DetailSection Section(string title, IReadOnlyList<Favourite> rows) => new(
        $"{title} ({rows.Count})",
        [
            .. rows.Select(row => new EntryItem(row.Label, row.LabGroup.Length > 0 ? $"{row.ColumnName} · {row.LabGroup}" : row.ColumnName)
            {
                Text = row.Label == row.Value ? "" : $"Value: {row.Value}",
                Edits = [new EditOption("Delete", new RecordEdit.DeleteFavourite(row.ClientId)) { IsDestructive = true }],
            }),
        ]);
}

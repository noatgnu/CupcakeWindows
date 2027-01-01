using Cupcake.Core.Notebooks;

namespace Cupcake.Core.Browsing;

internal abstract class NotebookPage(BrowseSource source) : RecordPage
{
    protected BrowseSource Source { get; } = source;

    public override Task<DetailPage?> LoadAsync(DetailChoices choices, CancellationToken cancellationToken = default) =>
        Source.ReadAsync((context, viewer) => ReadAsync(context, viewer, choices, cancellationToken), cancellationToken);

    private protected abstract Task<DetailPage?> ReadAsync(
        NotebookContext context, Viewer viewer, DetailChoices choices, CancellationToken cancellationToken);
}

using Cupcake.Core.Editing;

namespace Cupcake.Core.Browsing;

public abstract class RecordBrowser(BrowseSource source)
{
    public abstract string Name { get; }

    public abstract string SearchHint { get; }

    public virtual RowList<BrowseFilter> Filters => [];

    public virtual RowList<EditOption> Edits => [];

    public virtual bool ReadsFromServer => false;

    protected BrowseSource Source { get; } = source;

    public abstract Task<BrowseResult> ListAsync(BrowseQuery query, CancellationToken cancellationToken = default);

    public virtual Task OpenedAsync(BrowseRow row, CancellationToken cancellationToken = default) => Task.CompletedTask;
}

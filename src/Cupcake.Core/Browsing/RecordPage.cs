using Cupcake.Core.Browsing.Records;
using Cupcake.Core.Notebooks;

namespace Cupcake.Core.Browsing;

public abstract class RecordPage
{
    private protected RecordPage(BrowseSource source)
    {
        Source = source;
    }

    protected BrowseSource Source { get; }

    public static RecordPage For(BrowseSource source, RecordLink link) => link switch
    {
        RecordLink.Protocol(var id) => new ProtocolPage(source, id),
        RecordLink.Session(var id) => new SessionPage(source, id),
        RecordLink.Folder(var id) => new FolderPage(source, id),
        RecordLink.Job(var id) => new JobPage(source, id),
        RecordLink.Project(var id) => new ProjectPage(source, id),
        RecordLink.Instrument(var id) => new InstrumentPage(source, id),
        RecordLink.MaintenanceLog(var id) => new MaintenancePage(source, id),
        RecordLink.MetadataTable(var id) => new MetadataTablePage(source, id),
        RecordLink.SamplePools(var id) => new SamplePoolsPage(source, id),
        RecordLink.StoredReagent(var id) => new StoredReagentPage(source, id),
        _ => throw new ArgumentOutOfRangeException(nameof(link), link, null),
    };

    public Task<DetailPage?> LoadAsync(DetailChoices choices, CancellationToken cancellationToken = default) =>
        Source.ReadAsync((context, viewer) => ReadAsync(context, viewer, choices, cancellationToken), cancellationToken);

    public virtual Task RefreshAsync(DetailChoices choices, bool includesNotes, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public virtual void Remember(DetailChoices choices)
    {
    }

    private protected abstract Task<DetailPage?> ReadAsync(
        NotebookContext context, Viewer viewer, DetailChoices choices, CancellationToken cancellationToken);
}

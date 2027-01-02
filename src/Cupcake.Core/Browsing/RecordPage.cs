using Cupcake.Core.Browsing.Records;
using Cupcake.Core.Metadata;
using Cupcake.Core.Metadata.Documents;
using Cupcake.Core.Reference;
using Cupcake.Core.Storage;
using Cupcake.Core.Sync;

namespace Cupcake.Core.Browsing;

public abstract class RecordPage
{
    private protected RecordPage()
    {
    }

    public static RecordPage For(BrowseSource source, RecordLink link) => link switch
    {
        RecordLink.Protocol(var id) => new ProtocolPage(source, id),
        RecordLink.ProtocolStep(var id) => new ProtocolStepPage(source, id),
        RecordLink.Session(var id) => new SessionPage(source, id),
        RecordLink.SessionStep(var session, var step) => new SessionPage(source, session, step),
        RecordLink.Folder(var id) => new FolderPage(source, id),
        RecordLink.Job(var id) => new JobPage(source, id),
        RecordLink.Project(var id) => new ProjectPage(source, id),
        RecordLink.Instrument(var id) => new InstrumentPage(source, id),
        RecordLink.MaintenanceLog(var id) => new MaintenancePage(source, id),
        RecordLink.MetadataTable(var id) => new MetadataTablePage(source, id),
        RecordLink.MetadataTables => new MetadataTablesPage(source),
        RecordLink.ProtocolsIoAccount => new ProtocolsIoAccountPage(source),
        RecordLink.LabGroups => new LabGroupsPage(source),
        RecordLink.LabGroup(var id) => new LabGroupPage(source, id),
        RecordLink.LabGroupPermissions(var id) => new LabGroupPermissionsPage(source, id),
        RecordLink.LabGroupInvitations => new LabGroupInvitationsPage(source),
        RecordLink.SamplePools(var id) => new SamplePoolsPage(source, id),
        RecordLink.Favourites => new FavouritesPage(source),
        RecordLink.ColumnTemplates => new ColumnTemplatesPage(source),
        RecordLink.ColumnTemplateGroup(var name, var type) => new ColumnTemplateGroupPage(source, name, type),
        RecordLink.ColumnTemplateShares(var id, var name) => new ColumnTemplateSharesPage(source, id, name),
        RecordLink.ServerTasks => new ServerTasksPage(source),
        RecordLink.ValidationReport(var id, var again) => new ValidationReportPage(source, id, again),
        RecordLink.StoredReagent(var id) => new StoredReagentPage(source, id),
        _ => throw new ArgumentOutOfRangeException(nameof(link), link, null),
    };

    public static RecordPage ListOf(SdrfDocuments documents) => new SdrfLibraryPage(documents);

    public static RecordPage For(SdrfDocuments documents, Guid documentId, ViewPreferences preferences, ReferenceStore? reference = null) =>
        new SdrfDocumentPage(documents, documentId, preferences, new OfflineTerms(reference));

    public static RecordPage For(OntologyTerm term) => new OntologyTermPage(term);

    public abstract Task<DetailPage?> LoadAsync(DetailChoices choices, CancellationToken cancellationToken = default);

    public virtual Task RefreshAsync(DetailChoices choices, bool includesNotes, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public virtual IReadOnlyList<LiveTopic> Topics => [];

    public virtual SdrfDocuments? Documents => null;

    public virtual ReferenceStore? Reference => null;

    public virtual Favourites? Favourites => null;

    public virtual Task<bool> FollowAsync(LiveEvent change, CancellationToken cancellationToken = default) => Task.FromResult(false);

    public virtual void Remember(DetailChoices choices)
    {
    }
}

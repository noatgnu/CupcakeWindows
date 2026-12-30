using Cupcake.Core.Notebooks.Entities;

namespace Cupcake.Core.Sync;

internal sealed class SyncServices(SyncConnection connection, AttachSdrfHandler attachHandler)
{
    private readonly ProtocolSync protocols = new(connection);
    private readonly SessionSync sessions = new(connection);
    private readonly ProjectSync projects = new(connection);
    private readonly InventorySync inventory = new(connection);
    private readonly InstrumentSync instruments = new(connection);
    private readonly InstrumentJobSync jobs = new(connection);
    private readonly JobNoteSync jobNotes = new(connection);
    private readonly StepNoteSync stepNotes = new(connection);
    private readonly SessionNoteSync sessionNotes = new(connection);
    private readonly TimeKeeperSync timeKeepers = new(connection);
    private readonly FavouriteSync favourites = new(connection);
    private readonly TranscriptionTermSync terms = new(connection);
    private readonly ReferenceSync references = new(connection);
    private readonly AttachSdrfSync attachments = new(connection, new InstrumentJobSync(connection), attachHandler);

    public MetadataColumnSync Columns { get; } = new(connection);

    public IReadOnlyList<(string Label, Func<CancellationToken, Task> Pull)> Pulls =>
    [
        ("protocols", protocols.PullAsync),
        ("sessions", sessions.PullAsync),
        ("step annotations", stepNotes.PullAsync),
        ("session annotations", sessionNotes.PullAsync),
        ("step reagents", inventory.PullStepReagentsAsync),
        ("storage locations", inventory.PullStorageObjectsAsync),
        ("reagents", inventory.PullReagentsAsync),
        ("stored reagents", inventory.PullStoredReagentsAsync),
        ("reagent actions", inventory.PullReagentActionsAsync),
        ("instruments", instruments.PullInstrumentsAsync),
        ("instrument bookings", instruments.PullUsageAsync),
        ("projects", projects.PullAsync),
        ("jobs", jobs.PullAsync),
        ("lab groups", references.PullLabGroupsAsync),
        ("table templates", references.PullTableTemplatesAsync),
        ("dictation terms", terms.PullAsync),
    ];

    public Task SendAsync(OutboxEntry entry, CancellationToken cancellationToken)
    {
        var id = entry.RelatedClientId;
        return entry.OperationType switch
        {
            OutboxOperationType.CreateProtocol => protocols.SendProtocolAsync(id, cancellationToken),
            OutboxOperationType.CreateSection => protocols.SendSectionAsync(id, cancellationToken),
            OutboxOperationType.CreateStep => protocols.SendStepAsync(id, cancellationToken),
            OutboxOperationType.CreateSession => sessions.SendAsync(id, cancellationToken),
            OutboxOperationType.CreateStepReagent => inventory.SendStepReagentAsync(id, cancellationToken),
            OutboxOperationType.CreateTextAnnotation => stepNotes.SendTextAsync(id, cancellationToken),
            OutboxOperationType.CreateStoredReagent => inventory.SendStoredReagentAsync(id, cancellationToken),
            OutboxOperationType.UpdateStoredReagent => inventory.SendStoredReagentEditAsync(id, cancellationToken),
            OutboxOperationType.DeleteStoredReagent =>
                inventory.DeleteStoredReagentAsync(OutboxPayload.Read<DeleteStoredReagentPayload>(entry).ServerId, cancellationToken),
            OutboxOperationType.CreateReagentAction => inventory.SendReagentActionAsync(id, cancellationToken),
            OutboxOperationType.CreateInstrumentUsage => instruments.SendUsageAsync(id, cancellationToken),
            OutboxOperationType.CreateProject => projects.SendAsync(id, cancellationToken),
            OutboxOperationType.CreateInstrumentJob => jobs.SendAsync(id, cancellationToken),
            OutboxOperationType.CreateStepAudioAnnotation
                or OutboxOperationType.CreateStepImageAnnotation
                or OutboxOperationType.CreateStepVideoAnnotation
                or OutboxOperationType.CreateStepSketchAnnotation => stepNotes.SendFileAsync(id, cancellationToken),
            OutboxOperationType.CreateSessionAudioAnnotation
                or OutboxOperationType.CreateSessionImageAnnotation
                or OutboxOperationType.CreateSessionVideoAnnotation
                or OutboxOperationType.CreateSessionSketchAnnotation => sessionNotes.SendFileAsync(id, cancellationToken),
            OutboxOperationType.SyncTimeKeeperAction =>
                timeKeepers.SendActionAsync(id, OutboxPayload.Read<TimeKeeperActionPayload>(entry).Action, cancellationToken),
            OutboxOperationType.CreateFavouriteMetadataOption => favourites.SendAsync(id, cancellationToken),
            OutboxOperationType.DeleteFavouriteMetadataOption =>
                favourites.DeleteAsync(OutboxPayload.Read<DeleteFavouriteMetadataOptionPayload>(entry).ServerId, cancellationToken),
            OutboxOperationType.UpdateMetadataColumnValue =>
                Columns.SendValueAsync(entry.Id, OutboxPayload.Read<UpdateMetadataColumnValuePayload>(entry), cancellationToken),
            OutboxOperationType.BulkUpdateMetadataColumnValues =>
                Columns.SendSampleValuesAsync(entry.Id, OutboxPayload.Read<BulkUpdateMetadataColumnValuesPayload>(entry), cancellationToken),
            OutboxOperationType.AddMetadataColumn =>
                Columns.SendColumnAsync(OutboxPayload.Read<AddMetadataColumnPayload>(entry), cancellationToken),
            OutboxOperationType.UpdateStorageObjectAccess =>
                inventory.SendStorageAccessAsync(OutboxPayload.Read<UpdateStorageObjectAccessPayload>(entry).ServerId, cancellationToken),
            OutboxOperationType.CreateSessionTextAnnotation => sessionNotes.SendTextAsync(id, cancellationToken),
            OutboxOperationType.SetSessionAnnotationMetadataValue =>
                sessionNotes.SendMetadataValueAsync(
                    id, OutboxPayload.Read<SetSessionAnnotationMetadataValuePayload>(entry), cancellationToken),
            OutboxOperationType.CreateTranscriptionTerm => terms.SendAsync(id, cancellationToken),
            OutboxOperationType.UpdateTranscriptionTerm => terms.SendEditAsync(id, cancellationToken),
            OutboxOperationType.DeleteTranscriptionTerm =>
                terms.DeleteAsync(OutboxPayload.Read<DeleteTranscriptionTermPayload>(entry).ServerId, cancellationToken),
            OutboxOperationType.UpdateStepAnnotationTranscription => stepNotes.SendTranscriptAsync(id, cancellationToken),
            OutboxOperationType.RequestStepAnnotationTranscription => stepNotes.RequestTranscriptionAsync(id, cancellationToken),
            OutboxOperationType.UpdateSessionAnnotationTranscription => sessionNotes.SendTranscriptAsync(id, cancellationToken),
            OutboxOperationType.RequestSessionAnnotationTranscription => sessionNotes.RequestTranscriptionAsync(id, cancellationToken),
            OutboxOperationType.CreateInstrumentJobTextNote => jobNotes.SendTextAsync(id, cancellationToken),
            OutboxOperationType.CreateInstrumentJobFileNote => jobNotes.SendFileNoteAsync(id, cancellationToken),
            OutboxOperationType.UpdateInstrumentJobNoteTranscription => jobNotes.SendTranscriptAsync(id, cancellationToken),
            OutboxOperationType.RequestInstrumentJobNoteTranscription => jobNotes.RequestTranscriptionAsync(id, cancellationToken),
            OutboxOperationType.AttachLocalSdrfToJob => attachments.SendAsync(entry, cancellationToken),
            _ => throw new SyncException("Cupcake can't read this saved change."),
        };
    }
}

using Cupcake.Core.Notebooks.Entities;

namespace Cupcake.Core.Sync;

internal sealed class SyncServices(SyncConnection connection, LiveUpdates live, AttachSdrfHandler attachHandler)
{
    private readonly TranscriptionTermSync terms = new(connection);
    private readonly ReferenceSync references = new(connection);
    private readonly AttachSdrfSync attachments = new(connection, new InstrumentJobSync(connection), attachHandler);

    public SessionSync Sessions { get; } = new(connection);

    public InventorySync Inventory { get; } = new(connection);

    public InstrumentSync Instruments { get; } = new(connection);

    public ProjectSync Projects { get; } = new(connection);

    public InstrumentJobSync Jobs { get; } = new(connection);

    public JobNoteSync JobNotes { get; } = new(connection);

    public StepNoteSync StepNotes { get; } = new(connection);

    public SessionNoteSync SessionNotes { get; } = new(connection);

    public TimeKeeperSync TimeKeepers { get; } = new(connection);

    public FavouriteSync Favourites { get; } = new(connection);

    public ProtocolSync Protocols { get; } = new(connection);

    public MetadataColumnSync Columns { get; } = new(connection);

    public ServerTaskSync Tasks { get; } = new(connection, new MetadataColumnSync(connection), live);

    public IReadOnlyList<(string Label, Func<CancellationToken, Task> Pull)> Pulls =>
    [
        ("protocols", Protocols.PullAsync),
        ("sessions", Sessions.PullAsync),
        ("step annotations", StepNotes.PullAsync),
        ("session annotations", SessionNotes.PullAsync),
        ("step reagents", Inventory.PullStepReagentsAsync),
        ("storage locations", Inventory.PullStorageObjectsAsync),
        ("reagents", Inventory.PullReagentsAsync),
        ("stored reagents", Inventory.PullStoredReagentsAsync),
        ("reagent actions", Inventory.PullReagentActionsAsync),
        ("instruments", Instruments.PullInstrumentsAsync),
        ("instrument bookings", Instruments.PullUsageAsync),
        ("projects", Projects.PullAsync),
        ("jobs", Jobs.PullAsync),
        ("lab groups", references.PullLabGroupsAsync),
        ("table templates", references.PullTableTemplatesAsync),
        ("dictation terms", terms.PullAsync),
    ];

    public Task SendAsync(OutboxEntry entry, CancellationToken cancellationToken)
    {
        var id = entry.RelatedClientId;
        return entry.OperationType switch
        {
            OutboxOperationType.CreateProtocol => Protocols.SendProtocolAsync(id, cancellationToken),
            OutboxOperationType.CreateSection => Protocols.SendSectionAsync(id, cancellationToken),
            OutboxOperationType.CreateStep => Protocols.SendStepAsync(id, cancellationToken),
            OutboxOperationType.CreateSession => Sessions.SendAsync(id, cancellationToken),
            OutboxOperationType.CreateStepReagent => Inventory.SendStepReagentAsync(id, cancellationToken),
            OutboxOperationType.CreateTextAnnotation => StepNotes.SendTextAsync(id, cancellationToken),
            OutboxOperationType.CreateStoredReagent => Inventory.SendStoredReagentAsync(id, cancellationToken),
            OutboxOperationType.UpdateStoredReagent => Inventory.SendStoredReagentEditAsync(id, cancellationToken),
            OutboxOperationType.DeleteStoredReagent =>
                Inventory.DeleteStoredReagentAsync(OutboxPayload.Read<DeleteStoredReagentPayload>(entry).ServerId, cancellationToken),
            OutboxOperationType.CreateReagentAction => Inventory.SendReagentActionAsync(id, cancellationToken),
            OutboxOperationType.CreateInstrumentUsage => Instruments.SendUsageAsync(id, cancellationToken),
            OutboxOperationType.CreateProject => Projects.SendAsync(id, cancellationToken),
            OutboxOperationType.CreateInstrumentJob => Jobs.SendAsync(id, cancellationToken),
            OutboxOperationType.CreateStepAudioAnnotation
                or OutboxOperationType.CreateStepImageAnnotation
                or OutboxOperationType.CreateStepVideoAnnotation
                or OutboxOperationType.CreateStepSketchAnnotation => StepNotes.SendFileAsync(id, cancellationToken),
            OutboxOperationType.CreateSessionAudioAnnotation
                or OutboxOperationType.CreateSessionImageAnnotation
                or OutboxOperationType.CreateSessionVideoAnnotation
                or OutboxOperationType.CreateSessionSketchAnnotation => SessionNotes.SendFileAsync(id, cancellationToken),
            OutboxOperationType.SyncTimeKeeperAction =>
                TimeKeepers.SendActionAsync(id, OutboxPayload.Read<TimeKeeperActionPayload>(entry).Action, cancellationToken),
            OutboxOperationType.CreateFavouriteMetadataOption => Favourites.SendAsync(id, cancellationToken),
            OutboxOperationType.DeleteFavouriteMetadataOption =>
                Favourites.DeleteAsync(OutboxPayload.Read<DeleteFavouriteMetadataOptionPayload>(entry).ServerId, cancellationToken),
            OutboxOperationType.UpdateMetadataColumnValue =>
                Columns.SendValueAsync(entry.Id, OutboxPayload.Read<UpdateMetadataColumnValuePayload>(entry), cancellationToken),
            OutboxOperationType.BulkUpdateMetadataColumnValues =>
                Columns.SendSampleValuesAsync(entry.Id, OutboxPayload.Read<BulkUpdateMetadataColumnValuesPayload>(entry), cancellationToken),
            OutboxOperationType.AddMetadataColumn =>
                Columns.SendColumnAsync(OutboxPayload.Read<AddMetadataColumnPayload>(entry), cancellationToken),
            OutboxOperationType.UpdateStorageObjectAccess =>
                Inventory.SendStorageAccessAsync(OutboxPayload.Read<UpdateStorageObjectAccessPayload>(entry).ServerId, cancellationToken),
            OutboxOperationType.CreateSessionTextAnnotation => SessionNotes.SendTextAsync(id, cancellationToken),
            OutboxOperationType.SetSessionAnnotationMetadataValue =>
                SessionNotes.SendMetadataValueAsync(
                    id, OutboxPayload.Read<SetSessionAnnotationMetadataValuePayload>(entry), cancellationToken),
            OutboxOperationType.CreateTranscriptionTerm => terms.SendAsync(id, cancellationToken),
            OutboxOperationType.UpdateTranscriptionTerm => terms.SendEditAsync(id, cancellationToken),
            OutboxOperationType.DeleteTranscriptionTerm =>
                terms.DeleteAsync(OutboxPayload.Read<DeleteTranscriptionTermPayload>(entry).ServerId, cancellationToken),
            OutboxOperationType.UpdateStepAnnotationTranscription => StepNotes.SendTranscriptAsync(id, cancellationToken),
            OutboxOperationType.RequestStepAnnotationTranscription => StepNotes.RequestTranscriptionAsync(id, cancellationToken),
            OutboxOperationType.UpdateSessionAnnotationTranscription => SessionNotes.SendTranscriptAsync(id, cancellationToken),
            OutboxOperationType.RequestSessionAnnotationTranscription => SessionNotes.RequestTranscriptionAsync(id, cancellationToken),
            OutboxOperationType.CreateInstrumentJobTextNote => JobNotes.SendTextAsync(id, cancellationToken),
            OutboxOperationType.CreateInstrumentJobFileNote => JobNotes.SendFileNoteAsync(id, cancellationToken),
            OutboxOperationType.UpdateInstrumentJobNoteTranscription => JobNotes.SendTranscriptAsync(id, cancellationToken),
            OutboxOperationType.RequestInstrumentJobNoteTranscription => JobNotes.RequestTranscriptionAsync(id, cancellationToken),
            OutboxOperationType.AttachLocalSdrfToJob => attachments.SendAsync(entry, cancellationToken),
            _ => throw new SyncException("Cupcake can't read this saved change."),
        };
    }
}

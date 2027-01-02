using Cupcake.Core.Browsing;
using Cupcake.Core.Metadata.Sheets;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Sync;

namespace Cupcake.Core.Editing;

public enum NoteInput
{
    Text,
    Photo,
    Video,
    Audio,
    Sketch,
    Calculator,
    MolarityCalculator,
    Booking,
}

public abstract record RecordEdit
{
    private RecordEdit()
    {
    }

    public sealed record NewSession(Guid? ProtocolClientId = null) : RecordEdit;

    public sealed record EditSession(Guid ClientId) : RecordEdit;

    public sealed record DeleteSession(Guid ClientId) : RecordEdit;

    public sealed record AddNote(Guid SessionClientId, Guid? StepClientId, NoteInput Input) : RecordEdit;

    public sealed record CrossOutNote(NoteKind Kind, Guid ClientId, bool Scratched) : RecordEdit;

    public sealed record DeleteNote(NoteKind Kind, Guid ClientId) : RecordEdit;

    public sealed record ChangeTimer(Guid SessionClientId, Guid StepClientId, TimeKeeperAction Action) : RecordEdit;

    public sealed record MarkDone(Guid SessionClientId, Guid ItemClientId, Guid StepClientId, bool IsDone) : RecordEdit;

    public sealed record AddVariation(Guid SessionClientId, Guid StepClientId) : RecordEdit;

    public sealed record DeleteVariation(long ServerId) : RecordEdit;

    public sealed record ManageAccess(RecordLink Record) : RecordEdit;

    public sealed record DeleteFolder(long ServerId) : RecordEdit;

    public sealed record NewFolder(long? SessionServerId, long? ParentServerId) : RecordEdit;

    public sealed record RenameFolder(long ServerId) : RecordEdit;

    public sealed record MoveFolder(long ServerId, long SessionServerId) : RecordEdit;

    public sealed record AddFolderNote(long FolderServerId) : RecordEdit;

    public sealed record NewProtocol : RecordEdit;

    public sealed record ImportProtocol : RecordEdit;

    public sealed record EditProtocol(Guid ClientId) : RecordEdit;

    public sealed record DeleteProtocol(Guid ClientId) : RecordEdit;

    public sealed record RateProtocol(Guid ClientId) : RecordEdit;

    public sealed record ExportProtocol(Guid ClientId) : RecordEdit;

    public sealed record ExportProtocolToProtocolsIo(Guid ClientId) : RecordEdit;

    public sealed record ExportSessionToProtocolsIo(Guid ClientId) : RecordEdit;

    public sealed record OpenProtocolsIoResult(string TaskId) : RecordEdit;

    public sealed record ConnectProtocolsIo : RecordEdit;

    public sealed record DisconnectProtocolsIo : RecordEdit;

    public sealed record AddSection(Guid ProtocolClientId) : RecordEdit;

    public sealed record RenameSection(Guid ClientId) : RecordEdit;

    public sealed record DeleteSection(Guid ClientId) : RecordEdit;

    public sealed record AddStep(Guid SectionClientId) : RecordEdit;

    public sealed record EditStep(Guid ClientId) : RecordEdit;

    public sealed record DeleteStep(Guid ClientId) : RecordEdit;

    public sealed record AttachReagent(Guid StepClientId) : RecordEdit;

    public sealed record EditStepReagent(Guid ClientId) : RecordEdit;

    public sealed record RemoveStepReagent(Guid ClientId) : RecordEdit;

    public sealed record NewLocation(long? ParentServerId) : RecordEdit;

    public sealed record EditLocation(long ServerId) : RecordEdit;

    public sealed record DeleteLocation(long ServerId) : RecordEdit;

    public sealed record NewStoredReagent(long LocationServerId) : RecordEdit;

    public sealed record EditStoredReagent(Guid ClientId) : RecordEdit;

    public sealed record DeleteStoredReagent(Guid ClientId) : RecordEdit;

    public sealed record RecordStock(Guid StoredReagentClientId) : RecordEdit;

    public sealed record ChangeStockNotifications(Guid StoredReagentClientId) : RecordEdit;

    public sealed record AddDocument(Guid StoredReagentClientId) : RecordEdit;

    public sealed record DeleteDocument(long ServerId) : RecordEdit;

    public sealed record NewInstrument : RecordEdit;

    public sealed record EditInstrument(long ServerId) : RecordEdit;

    public sealed record SwitchInstrument(long ServerId, bool IsEnabled) : RecordEdit;

    public sealed record DeleteInstrument(long ServerId) : RecordEdit;

    public sealed record BookInstrument(long ServerId, bool IsAccessKnown = true) : RecordEdit;

    public sealed record GiveInstrumentAccess(long InstrumentServerId) : RecordEdit;

    public sealed record ChangeInstrumentAccess(long ServerId) : RecordEdit;

    public sealed record RemoveInstrumentAccess(long ServerId, string Person) : RecordEdit;

    public sealed record AddSupport(long InstrumentServerId) : RecordEdit;

    public sealed record EditSupport(long ServerId) : RecordEdit;

    public sealed record DeleteSupport(long ServerId) : RecordEdit;

    public sealed record AddContact(long SupportServerId, bool AsVendor) : RecordEdit;

    public sealed record RemoveContact(long ServerId, string Name) : RecordEdit;

    public sealed record LogMaintenance(long InstrumentServerId) : RecordEdit;

    public sealed record CompleteMaintenance(long ServerId, long InstrumentServerId) : RecordEdit;

    public sealed record AddMaintenanceNote(long LogServerId) : RecordEdit;

    public sealed record AttachToMaintenance(long LogServerId) : RecordEdit;

    public sealed record AddInstrumentFile(long InstrumentServerId) : RecordEdit;

    public sealed record OpenFile(string Address) : RecordEdit;

    public sealed record DeleteFile(long ServerId, string Name, bool IsMaintenance) : RecordEdit;

    public sealed record NewJob : RecordEdit;

    public sealed record EditJob(Guid ClientId) : RecordEdit;

    public sealed record ChangeJobProject(Guid ClientId) : RecordEdit;

    public sealed record EditJobFunding(Guid ClientId) : RecordEdit;

    public sealed record ChangeJobLabGroup(Guid ClientId) : RecordEdit;

    public sealed record AssignJobStaff(Guid ClientId) : RecordEdit;

    public sealed record SubmitJob(Guid ClientId) : RecordEdit;

    public sealed record CancelJob(Guid ClientId) : RecordEdit;

    public sealed record BookForJob(Guid ClientId) : RecordEdit;

    public sealed record AddJobNote(Guid JobClientId, NoteInput Input) : RecordEdit;

    public sealed record CreateMetadataTable(Guid JobClientId) : RecordEdit;

    public sealed record EditMetadataTable(long ServerId) : RecordEdit;

    public sealed record RemoveSamples(long TableServerId) : RecordEdit;

    public sealed record AddMetadataColumn(long TableServerId) : RecordEdit;

    public sealed record EditMetadataColumn(long ServerId) : RecordEdit;

    public sealed record RemoveMetadataColumn(long ServerId) : RecordEdit;

    public sealed record AutofillColumn(long ServerId) : RecordEdit;

    public sealed record ReplaceColumnValue(long ServerId) : RecordEdit;

    public sealed record OpenSamplePools(long TableServerId) : RecordEdit;

    public sealed record NewSamplePool(long TableServerId) : RecordEdit;

    public sealed record EditSamplePool(long ServerId) : RecordEdit;

    public sealed record DeleteSamplePool(long ServerId) : RecordEdit;

    public sealed record ExportTable(long ServerId) : RecordEdit;

    public sealed record ImportTable(long ServerId) : RecordEdit;

    public sealed record ValidateTable(long ServerId, TableValidationRequest? Previous = null) : RecordEdit;

    public sealed record OpenServerTasks : RecordEdit;

    public sealed record OpenValidationReport(string TaskId) : RecordEdit;

    public sealed record DownloadTaskFile(string TaskId) : RecordEdit;

    public sealed record RetryServerTask(string TaskId) : RecordEdit;

    public sealed record RemoveServerTask(string TaskId, bool IsFinished) : RecordEdit;

    public sealed record ClearServerTasks : RecordEdit;

    public sealed record EditColumnValue(long ServerId) : RecordEdit;

    public sealed record EditSampleValues(long ColumnServerId, int? Sample = null) : RecordEdit;

    public sealed record FillCells(SheetTable Table, SheetRange Range) : RecordEdit;

    public sealed record PasteCells(SheetTable Table, SheetPosition Start, string Text) : RecordEdit;

    public sealed record ReplaceInCells(SheetTable Table, long? ColumnServerId, bool InWholeTable) : RecordEdit;

    public sealed record OpenFavourites : RecordEdit;

    public sealed record DeleteFavourite(Guid ClientId) : RecordEdit;

    public sealed record OpenColumnTemplates : RecordEdit;

    public sealed record OpenMetadataTables : RecordEdit;

    public sealed record NewMetadataTable : RecordEdit;

    public sealed record OpenLabGroups : RecordEdit;

    public sealed record OpenLabGroupInvitations : RecordEdit;

    public sealed record OpenLabGroupPermissions(long GroupId) : RecordEdit;

    public sealed record NewLabGroup : RecordEdit;

    public sealed record EditLabGroup(long GroupId) : RecordEdit;

    public sealed record LeaveLabGroup(long GroupId, string Name) : RecordEdit;

    public sealed record InviteToLabGroup(long GroupId) : RecordEdit;

    public sealed record AddLabGroupMembers(long GroupId) : RecordEdit;

    public sealed record RemoveLabGroupMember(long GroupId, long UserId, string Person) : RecordEdit;

    public sealed record EditLabGroupPermission(long GroupId, long UserId, string Person) : RecordEdit;

    public sealed record CancelLabGroupInvitation(long InvitationId, string Email) : RecordEdit;

    public sealed record AcceptLabGroupInvitation(long InvitationId) : RecordEdit;

    public sealed record DeclineLabGroupInvitation(long InvitationId, string Name) : RecordEdit;

    public sealed record DeleteMetadataTable(long ServerId, string Name) : RecordEdit;

    public sealed record NewColumnTemplate : RecordEdit;

    public sealed record EditColumnTemplate(long ServerId) : RecordEdit;

    public sealed record DuplicateColumnTemplate(long ServerId) : RecordEdit;

    public sealed record DeleteColumnTemplate(long ServerId, string Name) : RecordEdit;

    public sealed record OpenColumnTemplateShares(long ServerId, string Name) : RecordEdit;

    public sealed record ShareColumnTemplate(long ServerId) : RecordEdit;

    public sealed record ChangeColumnTemplateShare(long ServerId, long UserId, string Person, string Level) : RecordEdit;

    public sealed record RemoveColumnTemplateShare(long ServerId, long UserId, string Person) : RecordEdit;

    public sealed record OpenSdrfDocuments : RecordEdit;

    public sealed record OpenSdrfDocument(Guid Id) : RecordEdit;

    public sealed record NewSdrfFromTemplate : RecordEdit;

    public sealed record NewBlankSdrf : RecordEdit;

    public sealed record OpenSdrfFile : RecordEdit;

    public sealed record DeleteSdrfDocument(Guid Id) : RecordEdit;

    public sealed record AddSdrfColumn : RecordEdit;

    public sealed record RemoveSdrfColumn(long ColumnId) : RecordEdit;

    public sealed record ReplaceInSdrfColumn(long ColumnId) : RecordEdit;

    public sealed record AttachSdrf : RecordEdit;

    public sealed record ExportSdrf : RecordEdit;

    public sealed record NewProject : RecordEdit;

    public sealed record EditProject(Guid ClientId) : RecordEdit;

    public sealed record DeleteProject(Guid ClientId) : RecordEdit;

    public sealed record Share(RecordLink Record) : RecordEdit;

    public sealed record ShareTable(long ServerId) : RecordEdit;

    public sealed record OverrideColumns(long ServerId) : RecordEdit;

    public sealed record ReorderColumns(long ServerId) : RecordEdit;
}

public sealed record EditOption(string Label, RecordEdit Edit)
{
    public bool IsDestructive { get; init; }

    public bool IsPrimary { get; init; }
}

public sealed record EditResult(RecordLink? Opens = null, bool ClosesRecord = false)
{
    public RecordLink? Presents { get; init; }

    public EditForm? Next { get; init; }

    public Uri? OpensPage { get; init; }

    public bool Refreshes { get; init; }

    public SheetEdit? Changed { get; init; }

    public SheetEdit? ToApply { get; init; }

    public EditReport? Report { get; init; }

    public IFileToSave? File { get; init; }

    public DocumentWindow? OpensWindow { get; init; }

    public bool SendsChanges { get; init; }
}

public sealed record DocumentWindow(Guid? DocumentId = null);

public sealed record EditReport(string Title, string Message);

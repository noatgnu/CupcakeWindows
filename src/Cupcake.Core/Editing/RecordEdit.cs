using Cupcake.Core.Browsing;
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

    public sealed record BookInstrument(long ServerId) : RecordEdit;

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

    public sealed record NewProject : RecordEdit;

    public sealed record EditProject(Guid ClientId) : RecordEdit;

    public sealed record DeleteProject(Guid ClientId) : RecordEdit;

    public sealed record Share(RecordLink Record) : RecordEdit;
}

public sealed record EditOption(string Label, RecordEdit Edit)
{
    public bool IsDestructive { get; init; }

    public bool IsPrimary { get; init; }
}

public sealed record EditResult(RecordLink? Opens = null, bool ClosesRecord = false)
{
    public Uri? OpensPage { get; init; }

    public bool Refreshes { get; init; }
}

using Cupcake.Core.Browsing;

namespace Cupcake.Core.Editing;

public interface IRecordEditor
{
    Task<EditForm> OpenAsync(RecordEdit edit, CancellationToken cancellationToken = default);
}

public sealed class RecordEditor(BrowseSource source) : IRecordEditor
{
    private readonly SessionForms sessions = new(source);
    private readonly NoteForms notes = new(source);
    private readonly JobNoteForms jobNotes = new(source, new NoteForms(source));
    private readonly BookingForms bookings = new(source);
    private readonly InstrumentForms instruments = new(source);
    private readonly InstrumentAccessForms instrumentAccess = new(source);
    private readonly SupportForms support = new(source);
    private readonly MaintenanceForms maintenance = new(source);
    private readonly JobForms jobs = new(source);
    private readonly ProjectForms projects = new(source);
    private readonly MetadataForms metadata = new(source);
    private readonly AutofillForms autofill = new(source);
    private readonly SamplePoolForms pools = new(source);
    private readonly TableFileForms tableFiles = new(source);
    private readonly TableColumnForms tableColumns = new(source, new TableFileForms(source));
    private readonly StepForms steps = new(source);
    private readonly AccessForms access = new(source);
    private readonly FolderForms folders = new(source);
    private readonly ProtocolForms protocols = new(source);
    private readonly ProtocolStepForms protocolSteps = new(source);
    private readonly StorageForms storage = new(source);
    private readonly StoredReagentForms stock = new(source);
    private readonly ShareForms sharing = new(source);
    private readonly FavouriteForms favourites = new(source);

    public Task<EditForm> OpenAsync(RecordEdit edit, CancellationToken cancellationToken = default) => edit switch
    {
        RecordEdit.NewSession(var protocol) => sessions.NewAsync(protocol, cancellationToken),
        RecordEdit.EditSession(var id) => sessions.EditAsync(id, cancellationToken),
        RecordEdit.DeleteSession(var id) => sessions.DeleteAsync(id, cancellationToken),
        RecordEdit.AddNote note => notes.AddAsync(note, cancellationToken),
        RecordEdit.CrossOutNote note => Task.FromResult(notes.CrossOut(note)),
        RecordEdit.DeleteNote note => Task.FromResult(notes.Delete(note)),
        RecordEdit.ChangeTimer timer => Task.FromResult(steps.ChangeTimer(timer)),
        RecordEdit.MarkDone mark => Task.FromResult(steps.MarkDone(mark)),
        RecordEdit.AddVariation variation => Task.FromResult(steps.AddVariation(variation)),
        RecordEdit.DeleteVariation(var id) => Task.FromResult(steps.DeleteVariation(id)),
        RecordEdit.ManageAccess(RecordLink.Location(var id)) => storage.AccessAsync(id, cancellationToken),
        RecordEdit.ManageAccess(RecordLink.StoredReagent(var id)) => stock.AccessAsync(id, cancellationToken),
        RecordEdit.ManageAccess(var record) => access.OpenAsync(record, cancellationToken),
        RecordEdit.DeleteFolder(var id) => Task.FromResult(folders.Delete(id)),
        RecordEdit.NewFolder folder => Task.FromResult(folders.New(folder)),
        RecordEdit.RenameFolder(var id) => folders.RenameAsync(id, cancellationToken),
        RecordEdit.MoveFolder move => folders.MoveAsync(move, cancellationToken),
        RecordEdit.AddFolderNote(var id) => Task.FromResult(folders.AddNote(id)),
        RecordEdit.NewProtocol => Task.FromResult(protocols.New()),
        RecordEdit.ImportProtocol => Task.FromResult(protocols.Import()),
        RecordEdit.EditProtocol(var id) => protocols.EditAsync(id, cancellationToken),
        RecordEdit.DeleteProtocol(var id) => protocols.DeleteAsync(id, cancellationToken),
        RecordEdit.RateProtocol(var id) => protocols.RateAsync(id, cancellationToken),
        RecordEdit.ExportProtocol(var id) => Task.FromResult(protocols.Export(id)),
        RecordEdit.AddSection(var id) => Task.FromResult(protocolSteps.AddSection(id)),
        RecordEdit.RenameSection(var id) => protocolSteps.RenameSectionAsync(id, cancellationToken),
        RecordEdit.DeleteSection(var id) => protocolSteps.DeleteSectionAsync(id, cancellationToken),
        RecordEdit.AddStep(var id) => Task.FromResult(protocolSteps.AddStep(id)),
        RecordEdit.EditStep(var id) => protocolSteps.EditStepAsync(id, cancellationToken),
        RecordEdit.DeleteStep(var id) => Task.FromResult(protocolSteps.DeleteStep(id)),
        RecordEdit.AttachReagent(var id) => protocolSteps.AttachReagentAsync(id, cancellationToken),
        RecordEdit.EditStepReagent(var id) => protocolSteps.EditReagentAsync(id, cancellationToken),
        RecordEdit.RemoveStepReagent(var id) => protocolSteps.RemoveReagentAsync(id, cancellationToken),
        RecordEdit.NewLocation(var parent) => Task.FromResult(storage.New(parent)),
        RecordEdit.EditLocation(var id) => storage.EditAsync(id, cancellationToken),
        RecordEdit.DeleteLocation(var id) => storage.DeleteAsync(id, cancellationToken),
        RecordEdit.NewStoredReagent(var location) => stock.NewAsync(location, cancellationToken),
        RecordEdit.EditStoredReagent(var id) => stock.EditAsync(id, cancellationToken),
        RecordEdit.DeleteStoredReagent(var id) => stock.DeleteAsync(id, cancellationToken),
        RecordEdit.RecordStock(var id) => stock.RecordActionAsync(id, cancellationToken),
        RecordEdit.ChangeStockNotifications(var id) => stock.NotifyAsync(id, cancellationToken),
        RecordEdit.AddDocument(var id) => stock.AddDocumentAsync(id, cancellationToken),
        RecordEdit.DeleteDocument(var id) => Task.FromResult(stock.DeleteDocument(id)),
        RecordEdit.NewInstrument => Task.FromResult(instruments.New()),
        RecordEdit.EditInstrument(var id) => instruments.EditAsync(id, cancellationToken),
        RecordEdit.SwitchInstrument change => instruments.SwitchAsync(change, cancellationToken),
        RecordEdit.DeleteInstrument(var id) => instruments.DeleteAsync(id, cancellationToken),
        RecordEdit.BookInstrument(var id, var isAccessKnown) => bookings.ForInstrumentAsync(id, isAccessKnown, cancellationToken),
        RecordEdit.GiveInstrumentAccess(var id) => Task.FromResult(instrumentAccess.Give(id)),
        RecordEdit.ChangeInstrumentAccess(var id) => instrumentAccess.ChangeAsync(id, cancellationToken),
        RecordEdit.RemoveInstrumentAccess removal => Task.FromResult(instrumentAccess.Remove(removal)),
        RecordEdit.AddSupport(var id) => Task.FromResult(support.Add(id)),
        RecordEdit.EditSupport(var id) => support.EditAsync(id, cancellationToken),
        RecordEdit.DeleteSupport(var id) => Task.FromResult(support.Delete(id)),
        RecordEdit.AddContact contact => Task.FromResult(support.AddContact(contact)),
        RecordEdit.RemoveContact contact => Task.FromResult(support.RemoveContact(contact)),
        RecordEdit.LogMaintenance(var id) => Task.FromResult(maintenance.Log(id)),
        RecordEdit.CompleteMaintenance log => Task.FromResult(maintenance.Complete(log)),
        RecordEdit.AddMaintenanceNote(var id) => Task.FromResult(maintenance.AddNote(id)),
        RecordEdit.AttachToMaintenance(var id) => Task.FromResult(maintenance.AttachToLog(id)),
        RecordEdit.AddInstrumentFile(var id) => maintenance.AddFileAsync(id, cancellationToken),
        RecordEdit.OpenFile(var address) => Task.FromResult(maintenance.OpenFile(address)),
        RecordEdit.DeleteFile file => Task.FromResult(maintenance.DeleteFile(file)),
        RecordEdit.NewJob => jobs.NewAsync(cancellationToken),
        RecordEdit.EditJob(var id) => jobs.DetailsAsync(id, cancellationToken),
        RecordEdit.ChangeJobProject(var id) => jobs.ProjectAsync(id, cancellationToken),
        RecordEdit.EditJobFunding(var id) => jobs.FundingAsync(id, cancellationToken),
        RecordEdit.ChangeJobLabGroup(var id) => jobs.LabGroupAsync(id, cancellationToken),
        RecordEdit.AssignJobStaff(var id) => jobs.StaffAsync(id, cancellationToken),
        RecordEdit.SubmitJob(var id) => Task.FromResult(jobs.Submit(id)),
        RecordEdit.CancelJob(var id) => Task.FromResult(jobs.Cancel(id)),
        RecordEdit.BookForJob(var id) => bookings.ForJobAsync(id, cancellationToken),
        RecordEdit.AddJobNote note => jobNotes.AddAsync(note, cancellationToken),
        RecordEdit.CreateMetadataTable(var id) => metadata.CreateAsync(id, cancellationToken),
        RecordEdit.EditMetadataTable(var id) => metadata.TableAsync(id, cancellationToken),
        RecordEdit.RemoveSamples(var id) => metadata.RemoveSamplesAsync(id, cancellationToken),
        RecordEdit.AddMetadataColumn(var id) => Task.FromResult(metadata.AddColumn(id)),
        RecordEdit.EditMetadataColumn(var id) => metadata.ColumnAsync(id, cancellationToken),
        RecordEdit.RemoveMetadataColumn(var id) => metadata.RemoveColumnAsync(id, cancellationToken),
        RecordEdit.AutofillColumn(var id) => autofill.FillAsync(id, cancellationToken),
        RecordEdit.ReplaceColumnValue(var id) => autofill.ReplaceAsync(id, cancellationToken),
        RecordEdit.OpenSamplePools(var id) => Task.FromResult(SamplePoolForms.Open(id)),
        RecordEdit.NewSamplePool(var id) => pools.NewAsync(id, cancellationToken),
        RecordEdit.EditSamplePool(var id) => pools.EditAsync(id, cancellationToken),
        RecordEdit.DeleteSamplePool(var id) => pools.DeleteAsync(id, cancellationToken),
        RecordEdit.ExportTable(var id) => tableFiles.ExportAsync(id, cancellationToken),
        RecordEdit.ImportTable(var id) => tableFiles.ImportAsync(id, cancellationToken),
        RecordEdit.ValidateTable(var id, var previous) => tableFiles.ValidateAsync(id, previous, cancellationToken),
        RecordEdit.OpenServerTasks => Task.FromResult(TableFileForms.Open(new RecordLink.ServerTasks())),
        RecordEdit.OpenValidationReport(var id) => Task.FromResult(TableFileForms.Present(new RecordLink.ValidationReport(id))),
        RecordEdit.DownloadTaskFile(var id) => Task.FromResult(tableFiles.Download(id)),
        RecordEdit.RetryServerTask(var id) => Task.FromResult(tableFiles.Retry(id)),
        RecordEdit.RemoveServerTask(var id, var isFinished) => Task.FromResult(tableFiles.Remove(id, isFinished)),
        RecordEdit.ClearServerTasks => Task.FromResult(tableFiles.Clear()),
        RecordEdit.EditColumnValue(var id) => metadata.ValueAsync(id, forSamples: false, null, cancellationToken),
        RecordEdit.EditSampleValues(var id, var sample) => metadata.ValueAsync(id, forSamples: true, sample, cancellationToken),
        RecordEdit.FillCells(var table, var range) => Task.FromResult(SheetForms.Fill(table, range)),
        RecordEdit.PasteCells paste => Task.FromResult(SheetForms.Paste(paste, source.OfflineTerms)),
        RecordEdit.ReplaceInCells replace => Task.FromResult(SheetForms.Replace(replace)),
        RecordEdit.OpenFavourites => Task.FromResult(FavouriteForms.Open()),
        RecordEdit.DeleteFavourite(var id) => favourites.DeleteAsync(id, cancellationToken),
        RecordEdit.OpenSdrfDocuments => Task.FromResult(SdrfLibrary.Open(new DocumentWindow())),
        RecordEdit.OpenSdrfDocument(var id) => Task.FromResult(SdrfLibrary.Open(new DocumentWindow(id))),
        RecordEdit.NewProject => Task.FromResult(projects.New()),
        RecordEdit.EditProject(var id) => projects.EditAsync(id, cancellationToken),
        RecordEdit.DeleteProject(var id) => projects.DeleteAsync(id, cancellationToken),
        RecordEdit.Share(var record) => sharing.OpenAsync(record, cancellationToken),
        RecordEdit.OverrideColumns(var id) => tableColumns.OverrideAsync(id, cancellationToken),
        RecordEdit.ReorderColumns(var id) => tableColumns.ReorderAsync(id, cancellationToken),
        RecordEdit.ShareTable(var id) => sharing.OpenTableAsync(id, cancellationToken),
        _ => throw new ArgumentOutOfRangeException(nameof(edit), edit, null),
    };
}

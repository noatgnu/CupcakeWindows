using System.Globalization;
using Cupcake.Core.Browsing;
using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Sync;

namespace Cupcake.Core.Editing;

internal sealed class MaintenanceForms(BrowseSource source)
{
    private const string Date = "date";
    private const string Type = "type";
    private const string Status = "status";
    private const string Description = "description";
    private const string Notes = "notes";
    private const string File = "file";
    private const string Folder = "folder";
    private static readonly string[] FolderOrder = ["Manuals", "Certificates", "Maintenance"];

    public EditForm Log(long instrumentServerId) => new()
    {
        Title = "Log Maintenance",
        SubmitLabel = "Save",
        Fields =
        [
            new MomentField(Date, "Date", source.Clock.GetUtcNow()),
            new ChoiceField(Type, "Type", Options("routine", "emergency", "other"), "routine") { IsRequired = true },
            new ChoiceField(Status, "Status", Options("pending", "in_progress", "completed", "requested", "cancelled"), "pending") { IsRequired = true },
            new TextField(Description, "Description (optional)") { IsMultiline = true },
            new TextField(Notes, "Notes (optional)") { IsMultiline = true },
        ],
        Submit = async (values, token) =>
        {
            await source.OnServerAsync(
                async (connection, services, running) =>
                {
                    await connection.PostAsync<CreateMaintenanceLogRequest, MaintenanceLogDto>(
                        "maintenance-logs/",
                        new CreateMaintenanceLogRequest
                        {
                            Instrument = instrumentServerId,
                            MaintenanceDate = ApiDate.Format(values.Moment(Date)),
                            MaintenanceType = values.Choice(Type)!,
                            Status = values.Choice(Status)!,
                            MaintenanceDescription = values.Text(Description) is { Length: > 0 } description ? description : null,
                            MaintenanceNotes = values.Text(Notes) is { Length: > 0 } notes ? notes : null,
                        },
                        running).ConfigureAwait(false);
                    await services.Instruments.RefreshMaintenanceAsync(instrumentServerId, running).ConfigureAwait(false);
                },
                token).ConfigureAwait(false);
            return new EditResult();
        },
    };

    public EditForm Complete(RecordEdit.CompleteMaintenance edit) => new()
    {
        Title = "Mark as Completed",
        SubmitLabel = "Mark as Completed",
        RunsAtOnce = true,
        Submit = async (_, token) =>
        {
            await source.OnServerAsync(
                async (connection, services, running) =>
                {
                    await connection.PatchAsync<UpdateMaintenanceLogStatusRequest, MaintenanceLogDto>(
                        $"maintenance-logs/{edit.ServerId}/", new UpdateMaintenanceLogStatusRequest { Status = "completed" }, running)
                        .ConfigureAwait(false);
                    await services.Instruments.RefreshMaintenanceAsync(edit.InstrumentServerId, running).ConfigureAwait(false);
                },
                token).ConfigureAwait(false);
            return new EditResult();
        },
    };

    public EditForm AddNote(long logServerId) => new()
    {
        Title = "Add Note",
        SubmitLabel = "Save",
        Fields = [new TextField(Notes, "Note") { IsRequired = true, IsMultiline = true }],
        Submit = async (values, token) =>
        {
            await source.OnServerAsync(
                (connection, _, running) => connection.PostAsync<CreateMaintenanceNoteRequest, MaintenanceLogAnnotationDto>(
                    "maintenance-log-annotations/",
                    new CreateMaintenanceNoteRequest
                    {
                        MaintenanceLog = logServerId,
                        AnnotationData = new MaintenanceNoteData { Annotation = values.Text(Notes), AnnotationType = "text" },
                    },
                    running),
                token).ConfigureAwait(false);
            return new EditResult { Refreshes = true };
        },
    };

    public EditForm AttachToLog(long logServerId) => new()
    {
        Title = "Attach File",
        SubmitLabel = "Attach",
        Fields = [new FileField(File, "File", [FileField.AnyExtension]) { IsRequired = true }],
        Submit = async (values, token) =>
        {
            var form = new MultipartForm().AddField("maintenance_log_id", logServerId.ToString(CultureInfo.InvariantCulture));
            await FileUpload.AddToAsync(form, values.Text(File), token).ConfigureAwait(false);
            await source.OnServerAsync(
                async (connection, _, running) =>
                {
                    var reply = await connection.Client.SendMultipartAsync<MaintenanceAttachmentUploadResponse>(
                        "upload/maintenance-log-annotation-chunks/", form, cancellationToken: running).ConfigureAwait(false);
                    FileUpload.RequireLinked(reply.MaintenanceLogAnnotationId, reply.Warning ?? reply.Error);
                },
                token).ConfigureAwait(false);
            return new EditResult { Refreshes = true };
        },
    };

    public async Task<EditForm> AddFileAsync(long instrumentServerId, CancellationToken cancellationToken)
    {
        IReadOnlyList<AnnotationFolderDto> folders = [];
        await source.OnServerAsync(
            async (connection, _, running) => folders = await connection
                .GetAsync<List<AnnotationFolderDto>>($"instruments/{instrumentServerId}/folders/", running).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
        RowList<FormOption> options =
        [
            .. folders.OrderBy(folder => Array.IndexOf(FolderOrder, folder.FolderName) is >= 0 and var index ? index : FolderOrder.Length)
                .Select(folder => new FormOption(folder.Id.ToString(CultureInfo.InvariantCulture), folder.FolderName)),
        ];
        return new EditForm
        {
            Title = "Add File",
            SubmitLabel = "Upload",
            Fields =
            [
                new ChoiceField(Folder, "Folder", options, options.Count > 0 ? options[0].Id : null)
                {
                    IsRequired = true, EmptyMessage = "This instrument has no file folders.",
                },
                new FileField(File, "File", [FileField.AnyExtension]) { IsRequired = true },
                new TextField(Description, "Description (optional)"),
            ],
            Submit = async (values, token) =>
            {
                var form = new MultipartForm()
                    .AddField("instrument_id", instrumentServerId.ToString(CultureInfo.InvariantCulture))
                    .AddField("folder_id", values.Choice(Folder)!)
                    .AddField("annotation", values.Text(Description));
                await FileUpload.AddToAsync(form, values.Text(File), token).ConfigureAwait(false);
                await source.OnServerAsync(
                    async (connection, _, running) =>
                    {
                        var reply = await connection.Client.SendMultipartAsync<InstrumentFileUploadResponse>(
                            "upload/instrument-annotation-chunks/", form, cancellationToken: running).ConfigureAwait(false);
                        FileUpload.RequireLinked(reply.InstrumentAnnotationId, reply.Warning ?? reply.Error);
                    },
                    token).ConfigureAwait(false);
                return new EditResult { Refreshes = true };
            },
        };
    }

    public EditForm DeleteFile(RecordEdit.DeleteFile edit) => new()
    {
        Title = "Delete File?",
        Message = $"\"{edit.Name}\" will be deleted for everyone. This can't be undone.",
        SubmitLabel = "Delete",
        IsDestructive = true,
        Submit = async (_, token) =>
        {
            var path = edit.IsMaintenance ? "maintenance-log-annotations/" : "instrument-annotations/";
            await source.OnServerAsync((connection, _, running) => connection.DeleteAsync($"{path}{edit.ServerId}/", running), token)
                .ConfigureAwait(false);
            return new EditResult { Refreshes = true };
        },
    };

    public EditForm OpenFile(string address) => new()
    {
        Title = "Open File",
        SubmitLabel = "Open",
        RunsAtOnce = true,
        Submit = (_, _) =>
        {
            var server = source.Sync?.Records.ServerAddress ?? throw new SyncException("Sign in to a server to do this.");
            return Uri.TryCreate(server, address, out var page) && (page.Scheme == Uri.UriSchemeHttp || page.Scheme == Uri.UriSchemeHttps)
                ? Task.FromResult(new EditResult { OpensPage = page })
                : throw new SyncException("The server gave an address for this file that Cupcake can't open.");
        },
    };

    private static RowList<FormOption> Options(params string[] values) =>
        [.. values.Select(value => new FormOption(value, Labels.Status(value)))];
}

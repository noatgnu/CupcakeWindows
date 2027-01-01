using System.Globalization;
using Cupcake.Core.Browsing;
using Cupcake.Core.Metadata;
using Cupcake.Core.Metadata.Documents;
using Cupcake.Core.Reference;
using Cupcake.Core.Storage;
using Cupcake.Core.Sync;

namespace Cupcake.Core.Editing;

public sealed class SdrfLibrary(SdrfDocuments documents, ViewPreferences preferences, Func<BrowseSource?> account, ReferenceStore? reference = null) : IRecordEditor
{
    private const string Name = "name";
    private const string Samples = "samples";
    private const string Template = "template";
    private const string File = "file";
    private const int UsualSamples = 6;

    public static RowList<EditOption> Edits { get; } =
    [
        new EditOption("New from SDRF Template", new RecordEdit.NewSdrfFromTemplate()) { IsPrimary = true },
        new EditOption("New Blank SDRF", new RecordEdit.NewBlankSdrf()) { IsPrimary = true },
        new EditOption("Open SDRF File…", new RecordEdit.OpenSdrfFile()) { IsPrimary = true },
    ];

    public SdrfDocuments Documents => documents;

    public RecordPage Page => RecordPage.ListOf(documents);

    internal ViewPreferences Preferences => preferences;

    internal ReferenceStore? Reference => reference;

    internal OfflineTerms OfflineTerms { get; } = new(reference);

    internal BrowseSource? Account => account();

    public SdrfDocumentEditor Edit(Guid documentId) => new(this, documentId);

    public Task<EditForm> OpenAsync(RecordEdit edit, CancellationToken cancellationToken = default) => Task.FromResult(edit switch
    {
        RecordEdit.OpenSdrfDocument(var id) => Open(new DocumentWindow(id)),
        RecordEdit.NewSdrfFromTemplate => FromTemplate(),
        RecordEdit.NewBlankSdrf => Blank(),
        RecordEdit.OpenSdrfFile => FromFile(),
        RecordEdit.DeleteSdrfDocument(var id) => Delete(id),
        _ => throw new ArgumentOutOfRangeException(nameof(edit), edit, null),
    });

    internal static EditForm Open(DocumentWindow window) => new()
    {
        Title = "SDRF Metadata Editor",
        SubmitLabel = "Open",
        RunsAtOnce = true,
        Submit = (_, _) => Task.FromResult(new EditResult { OpensWindow = window }),
    };

    internal static string? SampleCountProblem(FormValues values, string key = Samples) =>
        values.Number(key) is >= 1 and <= SdrfDocument.MostSamples and var count && double.IsInteger(count)
            ? null
            : $"The number of samples has to be a whole number from 1 to {SdrfDocument.MostSamples}.";

    private static NumberField SampleField() => new(Samples, "Samples", UsualSamples) { Least = 1, Most = SdrfDocument.MostSamples };

    private static EditResult Opens(SdrfDocument document) => new() { OpensWindow = new DocumentWindow(document.Id) };

    private EditForm FromTemplate() => new()
    {
        Title = "New from Template",
        SubmitLabel = "Create",
        Fields =
        [
            new TextField(Name, "Document name", "New SDRF Table"),
            SampleField(),
            new ChoiceField(
                Template,
                $"sdrf-pipelines Templates ({SdrfTemplates.All.Count})",
                [
                    .. SdrfTemplates.All.Select(template => new FormOption(template.Id, template.Name)
                    {
                        Detail = string.Create(
                            CultureInfo.InvariantCulture,
                            $"{template.Description}\n{template.Columns.Count} columns · {template.Columns.Count(column => column.Mandatory)} required"),
                    }),
                ],
                SdrfTemplates.All[0].Id) { IsRequired = true },
        ],
        Check = values => SampleCountProblem(values),
        Submit = (values, _) =>
        {
            var template = SdrfTemplates.All.First(template => template.Id == values.Choice(Template));
            var name = values.Text(Name);
            return Task.FromResult(Opens(documents.Create(template, name.Length > 0 ? name : template.Name, (int)values.Number(Samples)!.Value)));
        },
    };

    private EditForm Blank() => new()
    {
        Title = "New Blank SDRF",
        SubmitLabel = "Create",
        Fields = [new TextField(Name, "Document name", "Untitled SDRF") { IsRequired = true }, SampleField()],
        Check = values => SampleCountProblem(values),
        Submit = (values, _) => Task.FromResult(Opens(documents.CreateBlank(values.Text(Name), (int)values.Number(Samples)!.Value))),
    };

    private EditForm FromFile() => new()
    {
        Title = "Open SDRF File",
        Message = "Changes you make here are also saved in the file.",
        SubmitLabel = "Open",
        Fields = [new FileField(File, "SDRF file", [".tsv", ".txt"]) { IsRequired = true }],
        Submit = async (values, token) => Opens(await documents.OpenFileAsync(values.Text(File), token).ConfigureAwait(false)),
    };

    private EditForm Delete(Guid id)
    {
        var document = documents.Require(id);
        var isWaiting = document.Attachment is SdrfAttachment.Waiting;
        return new EditForm
        {
            Title = $"Delete {document.Name}?",
            Message = string.Join(' ', new[]
            {
                "This deletes the document from Cupcake on this computer. It can't be undone.",
                document.ExternalFile is { } file ? $"The file {Path.GetFileName(file)} is kept." : "",
                isWaiting ? $"It will no longer be attached to {document.Attachment!.JobName}." : "",
            }.Where(text => text.Length > 0)),
            SubmitLabel = "Delete",
            IsDestructive = true,
            Submit = async (_, token) =>
            {
                if (isWaiting && account()?.Sync is { } sync)
                {
                    await new SdrfAttachments(documents, sync).RemoveAsync(id, token).ConfigureAwait(false);
                }
                else
                {
                    documents.Remove(id);
                }

                return new EditResult { SendsChanges = isWaiting };
            },
        };
    }
}

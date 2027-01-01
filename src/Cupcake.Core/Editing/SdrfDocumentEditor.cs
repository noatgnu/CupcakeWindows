using Cupcake.Core.Browsing.Records;
using Cupcake.Core.Browsing;
using Cupcake.Core.Metadata.Documents;
using Cupcake.Core.Metadata.Sheets;
using Cupcake.Core.Metadata;
using Cupcake.Core.Reference;
using Cupcake.Core.Sync;

namespace Cupcake.Core.Editing;

public sealed class SdrfDocumentEditor(SdrfLibrary library, Guid documentId) : IRecordEditor, ISheetTarget
{
    private const string Name = "name";
    private const string Type = "type";
    private const string Ontology = "ontology";
    private const string Required = "required";
    private const string NamesTool = "namesTool";
    private const string MissingColumn = "This column isn't in the document anymore.";
    private readonly SdrfAttachForm attaching = new(library, documentId);

    public RecordPage Page => RecordPage.For(library.Documents, documentId, library.Preferences, library.Reference);

    public int SampleCount => library.Documents.Find(documentId)?.SampleCount ?? 0;

    public Task SetSampleCountAsync(int count, CancellationToken cancellationToken = default)
    {
        var chosen = Math.Clamp(count, 1, SdrfDocument.MostSamples);
        return SaveAsync(document => document.SampleCount == chosen ? document : document.WithSampleCount(chosen), cancellationToken);
    }

    public Task<EditForm> OpenAsync(RecordEdit edit, CancellationToken cancellationToken = default) => edit switch
    {
        RecordEdit.EditColumnValue(var id) => Task.FromResult(EditValue(id, forSamples: false, null)),
        RecordEdit.EditSampleValues(var id, var sample) => Task.FromResult(EditValue(id, forSamples: true, sample)),
        RecordEdit.FillCells(var table, var range) => Task.FromResult(SheetForms.Fill(table, range)),
        RecordEdit.PasteCells paste => Task.FromResult(SheetForms.Paste(paste, library.OfflineTerms)),
        RecordEdit.ReplaceInCells replace => Task.FromResult(SheetForms.Replace(replace)),
        RecordEdit.ReplaceInSdrfColumn(var id) => Task.FromResult(SheetForms.Replace(
            new RecordEdit.ReplaceInCells(SdrfDocumentPage.TableOf(library.Documents.Require(documentId)), id, InWholeTable: false))),
        RecordEdit.AddSdrfColumn => Task.FromResult(AddColumn()),
        RecordEdit.RemoveSdrfColumn(var id) => Task.FromResult(RemoveColumn(id)),
        RecordEdit.ExportSdrf => Task.FromResult(Export()),
        RecordEdit.AttachSdrf => attaching.OpenAsync(cancellationToken),
        _ => throw new ArgumentOutOfRangeException(nameof(edit), edit, null),
    };

    public async Task<SheetSaved> SaveAsync(SheetEdit edit, bool keepsNewerValues, CancellationToken cancellationToken)
    {
        var saved = new List<ColumnChange>();
        var failed = new List<ColumnChange>();
        var kept = 0;
        await SaveAsync(
            document =>
            {
                var columns = document.Columns.ToList();
                foreach (var change in edit.Columns)
                {
                    var index = columns.FindIndex(column => column.Id == change.ColumnId);
                    if (index < 0)
                    {
                        failed.Add(change);
                        continue;
                    }

                    var values = columns[index].ValuesFor(document.SampleCount).ToArray();
                    var current = keepsNewerValues ? change.WithoutNewer(values) : change;
                    kept += change.Samples.Count - current.Samples.Count;
                    if (current.Samples.Count == 0)
                    {
                        continue;
                    }

                    foreach (var sample in current.Samples.Where(sample => sample.Sample <= values.Length))
                    {
                        values[sample.Sample - 1] = sample.After;
                    }

                    columns[index] = columns[index].WithValues(values);
                    saved.Add(current);
                }

                return saved.Count > 0 ? document with { Columns = columns } : document;
            },
            cancellationToken).ConfigureAwait(false);
        return new SheetSaved(saved, failed, kept, failed.Count > 0 ? [MissingColumn] : [], IsQueued: false);
    }

    private async Task SaveAsync(Func<SdrfDocument, SdrfDocument> edit, CancellationToken cancellationToken)
    {
        var saved = library.Documents.Edit(documentId, edit);
        if (saved.Attachment is SdrfAttachment.Waiting && library.Account?.Sync is { } sync)
        {
            await new SdrfAttachments(library.Documents, sync).SendLatestAsync(documentId, cancellationToken).ConfigureAwait(false);
        }
    }

    private SdrfColumn RequireColumn(long id) =>
        library.Documents.Require(documentId).Columns.FirstOrDefault(column => column.Id == id) ?? throw new SyncException(MissingColumn);

    private EditForm EditValue(long id, bool forSamples, int? sample)
    {
        var count = SampleCount;
        var column = RequireColumn(id);
        var row = column.AsMetadataColumn();
        var rules = ColumnRules.Of(row);
        return ColumnValueForm.Open(
            row, rules, count, forSamples, sample, column.PossibleDefaultValues,
            (isModification, match) => rules.HasOntology && match == OntologyMatch.Contains
                ? (search, token) => library.OfflineTerms.SuggestNamesAsync(row, rules, search, isModification, token)
                : null,
            async (samples, value, token) =>
            {
                var current = RequireColumn(id);
                var values = current.ValuesFor(SampleCount);
                var change = SheetEdit.From(
                    $"Edit {current.AsMetadataColumn().Title}",
                    (samples ?? ColumnValues.SamplesWithoutOwnValue(current.AsMetadataColumn(), values.Count))
                        .Where(number => number <= values.Count)
                        .Select(number => (id, new SampleChange(number, values[number - 1], value))));
                await SaveAsync(change, keepsNewerValues: false, token).ConfigureAwait(false);
                return change;
            });
    }

    private EditForm AddColumn() => new()
    {
        Title = "Add Column",
        SubmitLabel = "Add",
        Fields =
        [
            new TextField(Name, "Header name (for example characteristics[treatment])") { IsRequired = true },
            new ChoiceField(
                Type, "Type", [.. new[] { "characteristics", "comment", "factor value", "special" }.Select(type => new FormOption(type, type))], "characteristics")
            {
                IsRequired = true,
            },
            new TextField(Ontology, "Ontology key (optional, for example ncbitaxon)"),
            new SwitchField(Required, "Required", false),
        ],
        Submit = async (values, token) =>
        {
            await SaveAsync(
                document => document.WithNewColumn(values.Text(Name), values.Choice(Type)!, values.Text(Ontology), values.IsOn(Required)), token)
                .ConfigureAwait(false);
            return new EditResult();
        },
    };

    private EditForm RemoveColumn(long id) => new()
    {
        Title = "Remove Column?",
        Message = $"\"{RequireColumn(id).AsMetadataColumn().Title}\" and its values will be removed from this document. This can't be undone.",
        SubmitLabel = "Remove",
        IsDestructive = true,
        Submit = async (_, token) =>
        {
            await SaveAsync(document => document with { Columns = [.. document.Columns.Where(column => column.Id != id)] }, token).ConfigureAwait(false);
            return new EditResult();
        },
    };

    private EditForm Export() => new()
    {
        Title = "Export TSV",
        Message = "Changes you make later are also saved in the exported file.",
        SubmitLabel = "Export",
        Fields = [new SwitchField(NamesTool, "Name Cupcake in the SDRF", library.Preferences.NamesCupcakeInSdrf)],
        Submit = (values, _) =>
        {
            library.Preferences.NamesCupcakeInSdrf = values.IsOn(NamesTool);
            return Task.FromResult(new EditResult
            {
                File = new ExportedDocument(library.Documents, documentId, values.IsOn(NamesTool) ? AnnotationTool.Current : null),
            });
        },
    };

    private sealed class ExportedDocument(SdrfDocuments documents, Guid id, string? tool) : IFileToSave
    {
        public string Name { get; } = documents.Require(id).FileName;

        public Task SaveToAsync(string destination, CancellationToken cancellationToken = default) =>
            Task.Run(() => documents.Export(id, destination, tool), cancellationToken);

        public void Dispose()
        {
        }
    }
}

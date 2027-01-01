using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Cupcake.Core.Metadata.Documents;
using Cupcake.Core.Metadata.Sheets;
using Cupcake.Core.Storage;
using Cupcake.Core.Sync;
using Xunit;

namespace Cupcake.Core.Tests.Documents;

public sealed class SdrfEditorTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("cupcake-tests-").FullName;
    private readonly ViewPreferences preferences;
    private readonly SdrfDocuments documents;
    private readonly SdrfLibrary library;

    public SdrfEditorTests()
    {
        preferences = new ViewPreferences(Path.Combine(directory, "preferences.json"));
        documents = Open();
        library = new SdrfLibrary(documents, preferences, () => null);
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private string Store => Path.Combine(directory, "SdrfDocuments");

    public void Dispose() => Directory.Delete(directory, recursive: true);

    [Fact]
    public async Task ADocumentMadeFromATemplateIsKept()
    {
        Assert.True(SdrfTemplates.All.Count >= 14);
        var form = await library.OpenAsync(new RecordEdit.NewSdrfFromTemplate(), Cancellation);
        var values = form.CreateValues();
        values["name"] = "Offline Experiment";
        values["samples"] = 4d;
        values["template"] = "ms-proteomics-human";
        var id = (await form.SubmitAsync(values, Cancellation)).OpensWindow!.DocumentId!.Value;

        var document = Open().Find(id)!;
        Assert.Equal(("Offline Experiment", "Human MS Proteomics", 4, 64), (document.Name, document.TemplateName, document.SampleCount, document.Columns.Count));
        Assert.Equal(["sample 1", "sample 2", "sample 3", "sample 4"], Column(document, "source name").ValuesFor(4));
        Assert.Equal(["run 1", "run 2", "run 3", "run 4"], Column(document, "assay name").ValuesFor(4));
        Assert.True(document.EmptyRequiredCells > 0);
        Assert.True(File.Exists(Path.Combine(Store, $"{id}.sdrf.tsv")));

        var page = await library.Edit(id).Page.LoadAsync([], Cancellation);
        var organism = page!.Sheet!.Columns.First(column => column.Title == "organism");
        Assert.All(organism.Cells, cell => Assert.Equal(CellState.Required, cell.State));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(501)]
    [InlineData(1.5)]
    public async Task TheNumberOfSamplesIsLimited(double samples)
    {
        var form = await library.OpenAsync(new RecordEdit.NewBlankSdrf(), Cancellation);
        var values = form.CreateValues();
        Assert.Null(form.ProblemWith(values));
        values["samples"] = samples;
        Assert.Equal("The number of samples has to be a whole number from 1 to 500.", form.ProblemWith(values));
    }

    [Fact]
    public async Task CellEditsAreSavedAtOnceAndCanBeUndone()
    {
        var document = documents.CreateBlank("Blank", 3);
        var editor = library.Edit(document.Id);
        var sheet = new SheetEditor(editor);
        var organism = Column(document, "characteristics[organism]").Id;

        var outcome = await sheet.ApplyAsync(Edit("Paste", organism, (2, "", "human"), (3, "", "human")), Cancellation);
        Assert.Equal(new SheetOutcome("Paste: 2 cells updated", "", true), outcome);
        Assert.Equal(["", "human", "human"], ValuesOf(document.Id, organism));
        Assert.Equal(2, documents.Find(document.Id)!.Version);

        var form = await editor.OpenAsync(new RecordEdit.EditSampleValues(organism, 1), Cancellation);
        var values = form.CreateValues();
        values["value"] = "not available";
        sheet.Record((await form.SubmitAsync(values, Cancellation)).Changed!);
        Assert.Equal(["not available", "human", "human"], ValuesOf(document.Id, organism));
        await sheet.UndoAsync(Cancellation);
        await sheet.UndoAsync(Cancellation);
        Assert.Equal(["", "", ""], ValuesOf(document.Id, organism));
        Assert.Equal(("Paste", null), (sheet.RedoLabel, sheet.UndoLabel));
    }

    [Fact]
    public async Task ColumnsAndSamplesCanBeAddedAndRemoved()
    {
        var document = documents.CreateBlank("Blank", 2);
        var editor = library.Edit(document.Id);
        await editor.SetSampleCountAsync(3, Cancellation);
        Assert.Equal(["sample 1", "sample 2", "sample 3"], ValuesOf(document.Id, 1));

        await SubmitAsync(editor, new RecordEdit.AddSdrfColumn(), ("name", "factor value[dose]"), ("type", "factor value"), ("ontology", "efo"), ("required", true));
        var dose = documents.Find(document.Id)!.Columns[^1];
        Assert.Equal((5L, "dose", "factor value", "efo", true), (dose.Id, dose.DisplayName, dose.Type, dose.OntologyType, dose.Mandatory));

        await SubmitAsync(editor, new RecordEdit.RemoveSdrfColumn(5));
        await SubmitAsync(editor, new RecordEdit.AddSdrfColumn(), ("name", "comment[label]"));
        var now = documents.Find(document.Id)!;
        Assert.Equal([1L, 2, 3, 4, 6], now.Columns.Select(column => column.Id));
        Assert.Equal(5, now.Version);

        var outcome = await new SheetEditor(editor).ApplyAsync(Edit("Paste", 5, (1, "", "x")), Cancellation);
        Assert.Equal(("", "This column isn't in the document anymore."), (outcome.Status, outcome.Problem));
    }

    [Fact]
    public async Task AddedSamplesGetNamesThatAreNotUsedYet()
    {
        var document = documents.CreateBlank("Blank", 3);
        var editor = library.Edit(document.Id);
        await editor.SaveAsync(Edit("Paste", 1, (2, "sample 2", "Sample 4")), false, Cancellation);
        await editor.SaveAsync(Edit("Paste", 2, (1, "", "human"), (2, "", "human"), (3, "", "human")), false, Cancellation);

        await editor.SetSampleCountAsync(5, Cancellation);
        Assert.Equal(["sample 1", "Sample 4", "sample 3", "sample 5", "sample 6"], ValuesOf(document.Id, 1));
        Assert.Equal(["run 1", "run 2", "run 3", "run 4", "run 5"], ValuesOf(document.Id, 3));
        Assert.Equal(["human", "human", "human", "human", "human"], ValuesOf(document.Id, 2));

        await editor.SetSampleCountAsync(2, Cancellation);
        Assert.Equal(["sample 1", "Sample 4"], ValuesOf(document.Id, 1));
        await editor.SetSampleCountAsync(3, Cancellation);
        Assert.Equal(["sample 1", "Sample 4", "sample 3"], ValuesOf(document.Id, 1));
    }

    [Fact]
    public async Task ThePageShowsWhatNeedsAttention()
    {
        var document = documents.CreateBlank("Blank", 2);
        var page = library.Edit(document.Id).Page;
        var shown = (await page.LoadAsync([], Cancellation))!;
        Assert.Contains(new Badge("Needs attention (2)", BadgeTone.Caution), shown.Badges);
        Assert.True(shown.ShowsGrid);
        Assert.Equal(["1 · sample 1", "2 · sample 2"], shown.Sheet!.Samples);
        Assert.Equal(["Find & Replace", "Remove Column"], shown.Sheet.Columns[0].Edits.Select(edit => edit.Label));

        var choices = new DetailChoices { ["needsAttention"] = 1, ["layout"] = 1 };
        page.Remember(choices);
        shown = (await page.LoadAsync(choices, Cancellation))!;
        Assert.Equal(["organism", "data file"], shown.Sheet!.Columns.Select(column => column.Title));
        Assert.True(preferences.GroupsMetadataByColumn);
        Assert.False((await page.LoadAsync([], Cancellation))!.ShowsGrid);
    }

    [Fact]
    public async Task ChangesAreWrittenBackToAnOpenedFile()
    {
        var file = Path.Combine(directory, "experiment.sdrf.tsv");
        await File.WriteAllTextAsync(file, "source name\tcomment[data file]\ns1\ta.raw\n", Cancellation);
        var id = (await SubmitAsync(library, new RecordEdit.OpenSdrfFile(), ("file", file))).OpensWindow!.DocumentId!.Value;
        Assert.Equal("experiment.sdrf", documents.Find(id)!.Name);
        Assert.Equal("source name\tcomment[data file]\ns1\ta.raw\n", await File.ReadAllTextAsync(file, Cancellation));

        await library.Edit(id).SaveAsync(Edit("Paste", 2, (1, "a.raw", "b.raw")), false, Cancellation);
        Assert.Equal("source name\tcomment[data file]\ns1\tb.raw\n", await File.ReadAllTextAsync(file, Cancellation));

        File.Delete(file);
        await library.Edit(id).SaveAsync(Edit("Paste", 2, (1, "b.raw", "c.raw")), false, Cancellation);
        Assert.False(File.Exists(file));
        var page = (await library.Edit(id).Page.LoadAsync([], Cancellation))!;
        Assert.Contains(page.Badges, badge => badge.Text.StartsWith("Changes aren't in experiment.sdrf.tsv.", StringComparison.Ordinal));

        var export = await SubmitAsync(library.Edit(id), new RecordEdit.ExportSdrf(), ("namesTool", true));
        Assert.Equal("experiment.sdrf.sdrf.tsv", export.File!.Name);
        await export.File.SaveToAsync(Path.Combine(directory, "exported.tsv"), Cancellation);
        Assert.Contains(AnnotationTool.Current, await File.ReadAllTextAsync(Path.Combine(directory, "exported.tsv"), Cancellation), StringComparison.Ordinal);
        Assert.True(preferences.NamesCupcakeInSdrf);
        var exported = documents.Find(id)!;
        Assert.Equal((Path.Combine(directory, "exported.tsv"), false), (exported.ExternalFile, exported.IsExternalFileBehind));

        await SubmitAsync(library, new RecordEdit.DeleteSdrfDocument(id));
        Assert.Empty(Open().All);
        Assert.Empty(Directory.GetFiles(Store));
        Assert.True(File.Exists(Path.Combine(directory, "exported.tsv")));
    }

    [Fact]
    public async Task AFileThatIsNotTextIsRefused()
    {
        var file = Path.Combine(directory, "picture.tsv");
        await File.WriteAllBytesAsync(file, [0xFF, 0xFE, 0x00, 0x80], Cancellation);
        var refused = await Assert.ThrowsAsync<SyncException>(() => documents.OpenFileAsync(file, Cancellation));
        Assert.Equal("The selected file is not valid UTF-8 text.", refused.Message);
        await Assert.ThrowsAsync<SyncException>(() => documents.OpenFileAsync(Path.Combine(directory, "missing.tsv"), Cancellation));
        Assert.Empty(documents.All);
    }

    [Fact]
    public async Task ADamagedDocumentDoesNotHideTheOthers()
    {
        documents.CreateBlank("Kept", 1);
        await File.WriteAllTextAsync(Path.Combine(Store, $"{Guid.NewGuid()}.meta.json"), "{", Cancellation);
        Assert.Equal("Kept", Assert.Single(Open().All).Name);
    }

    [Fact]
    public async Task AttachingNeedsAnAccount()
    {
        var document = documents.CreateBlank("Blank", 1);
        var result = await SubmitAsync(library.Edit(document.Id), new RecordEdit.AttachSdrf());
        Assert.Equal("Sign In Required", result.Report!.Title);
        Assert.Null(documents.Find(document.Id)!.Attachment);
    }

    private static SdrfColumn Column(SdrfDocument document, string name) => document.Columns.First(column => column.Name == name);

    private static SheetEdit Edit(string label, long column, params (int Sample, string Before, string After)[] changes) => new(
        label, [new ColumnChange(column, [.. changes.Select(change => new SampleChange(change.Sample, change.Before, change.After))])]);

    private static async Task<EditResult> SubmitAsync(IRecordEditor editor, RecordEdit edit, params (string Key, object Value)[] typed)
    {
        var form = await editor.OpenAsync(edit, Cancellation);
        var values = form.CreateValues();
        foreach (var (key, value) in typed)
        {
            values[key] = value;
        }

        return await form.SubmitAsync(values, Cancellation);
    }

    private SdrfDocuments Open() => new(Store);

    private IReadOnlyList<string> ValuesOf(Guid id, long column)
    {
        var document = documents.Find(id)!;
        return document.Columns.First(candidate => candidate.Id == column).ValuesFor(document.SampleCount);
    }
}

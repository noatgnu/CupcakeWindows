using System.Net;
using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Cupcake.Core.Metadata;
using Cupcake.Core.Metadata.Documents;
using Cupcake.Core.Metadata.Sheets;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Reference;
using Cupcake.Core.Tests.Browsing;
using Cupcake.Core.Tests.Sync;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Cupcake.Core.Tests.Reference;

public sealed class OfflineTermsTests : IDisposable
{
    private readonly ReferenceHarness reference = new();
    private readonly SyncHarness harness = new();
    private readonly SdrfDocuments documents;
    private readonly SdrfLibrary library;

    public OfflineTermsTests()
    {
        documents = new SdrfDocuments(reference.Paths.SdrfDocumentsDirectory);
        library = new SdrfLibrary(documents, reference.Preferences, () => null, reference.Store);
        foreach (var route in new[] { "ontology/search/suggest/", "column-templates/grouped_by_column/", "column-templates/" })
        {
            harness.On($"GET {route}", (_, _) => SyncHarness.NoConnection());
        }
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private BrowseSource Source => new(
        harness.Notebook, harness.Sync, () => false, new FixedClock(ReferenceHarness.Now), reference.Preferences, reference: reference.Store);

    private BrowseSource Standalone => new(
        harness.Notebook, null, () => true, new FixedClock(ReferenceHarness.Now), reference.Preferences, reference: reference.Store);

    public void Dispose()
    {
        harness.Dispose();
        reference.Dispose();
    }

    [Fact]
    public async Task ALocalDocumentSuggestsTermNames()
    {
        await reference.LoadAsync("species", "ncbi_taxonomy", "ms_unique_vocabularies", "unimod", "uberon", "bto");
        var editor = library.Edit(Document().Id);
        Assert.Equal(
            ["Homo sapiens (HUMAN · Species)", "Homo sapiens (human · NCBI Taxonomy)", "Homo sapiens neanderthalensis (Homo sapiens neanderthalensis · NCBI Taxonomy)"],
            await SuggestAsync(editor, "characteristics[organism]", "homo s"));
        Assert.Equal(["LTQ Orbitrap (MS:1000449 · MS Unique Vocabularies)"], await SuggestAsync(editor, "comment[instrument]", "ltq"));
        Assert.Equal(["liver (UBERON:0002107 · Uberon Anatomy)", "liver (BTO:0000759 · BRENDA Tissue Ontology)"], await SuggestAsync(editor, "characteristics[organism part]", "liver"));
        var modification = (await FieldAsync(editor, "comment[modification parameters]")).Search!;
        var options = await modification("phos", Cancellation);
        Assert.Equal(3, options.Count);
        Assert.Equal(["AC=UNIMOD:21", "CF=H O(3) P", "MM=79.966331", "TA=Y", "PP=Anywhere", "MT=Variable"], options[2].Fills.Select(fill => $"{fill.Id}={fill.Label}"));
    }

    [Fact]
    public async Task ALocalDocumentMarksValuesNoOntologyKnows()
    {
        var document = Document();
        var editor = library.Edit(document.Id);
        await SetAsync(editor, "characteristics[organism]", "homo sapiens");
        await SetAsync(editor, "characteristics[organism part]", "lever");
        await SetAsync(editor, "characteristics[disease]", "normal");
        Assert.Equal(["", "", ""], await ProblemsAsync(editor));
        await reference.LoadAsync("uberon", "species");
        Assert.Equal(["", "", ""], await ProblemsAsync(editor));
        await reference.LoadAsync("bto");
        Assert.Equal(["", "Not found in uberon/bto ontology", ""], await ProblemsAsync(editor));
        await SetAsync(editor, "characteristics[organism]", "hobbit");
        await SetAsync(editor, "characteristics[organism part]", "BTO:0000759");
        Assert.Equal(["Not found in ncbitaxon ontology", "", ""], await ProblemsAsync(editor));
        await SetAsync(editor, "characteristics[organism]", "Human");
        await SetAsync(editor, "characteristics[organism part]", "NT=lever;AC=UBERON:1");
        Assert.Equal(["", "", ""], await ProblemsAsync(editor));
    }

    [Fact]
    public async Task AValueMustBelongToTheKindOfTermItsColumnHolds()
    {
        static CachedMetadataColumn Named(long id, string name, string ontology, string value)
        {
            var column = Column(id, name);
            column.OntologyType = ontology;
            column.Value = value;
            return column;
        }

        await SaveTableAsync(
            Named(5, "comment[instrument]", "ms", "LTQ Orbitrap"),
            Named(6, "comment[instrument]", "ms", "Orbitrap attribute"),
            Named(7, "comment[ms2 mass analyzer]", "ms", "LTQ Orbitrap"),
            Named(8, "comment[method]", "ms", "Orbitrap attribute"));
        await reference.LoadAsync("ms_unique_vocabularies");
        var sheet = (await RecordPage.For(Source, new RecordLink.MetadataTable(2)).LoadAsync([], Cancellation))!.Sheet!;
        Assert.Equal(
            [null, "Not found in ms ontology", "Not found in ms ontology", null],
            sheet.Columns.Select(column => column.Cells[0].Problem));
    }

    [Fact]
    public async Task AColumnsOwnFilterLimitsItsTerms()
    {
        var wrong = Column(5, "comment[instrument]");
        wrong.Value = "LTQ Orbitrap";
        var right = Column(6, "comment[instrument]");
        right.Value = "Orbitrap attribute";
        await SaveTableAsync(wrong, right);
        await reference.LoadAsync("ms_unique_vocabularies", "system");
        var sheet = (await RecordPage.For(Source, new RecordLink.MetadataTable(2)).LoadAsync([], Cancellation))!.Sheet!;
        Assert.Equal(["Not found in ms_unique_vocabularies ontology", null], sheet.Columns.Select(column => column.Cells[0].Problem));
    }

    [Fact]
    public async Task PastedValuesAreChecked()
    {
        await reference.LoadAsync("species");
        var editor = library.Edit(Document().Id);
        var table = (await editor.Page.LoadAsync([], Cancellation))!.Sheet!;
        var column = table.Columns.Index().First(entry => entry.Item.Title == "organism").Index;
        var form = await editor.OpenAsync(new RecordEdit.PasteCells(table, new SheetPosition(column, 1), "Mus musculus\nhobbit"), Cancellation);
        var values = form.CreateValues();
        await form.Prepare!(values, Cancellation);
        var preview = form.Preview!(values);
        Assert.Equal(["", "Not found in ncbitaxon ontology"], preview.Lines.Select(line => line.Note));
        Assert.Equal("Paste Valid Only (1)", preview.OtherLabel);
        var unprepared = await editor.OpenAsync(new RecordEdit.PasteCells(table, new SheetPosition(column, 1), "Mus musculus\nhobbit"), Cancellation);
        values = unprepared.CreateValues();
        values.ChoseOther = true;
        var edit = (await unprepared.SubmitAsync(values, Cancellation)).ToApply!;
        Assert.Equal("Mus musculus", Assert.Single(Assert.Single(edit.Columns).Samples).After);
    }

    [Fact]
    public async Task AServerTableUsesTheStoreWhenTheServerCantBeReached()
    {
        await SaveTableAsync(Column(5, "characteristics[organism]"), Column(6, "comment[instrument]"), Column(7, "comment[modification parameters]"));
        await Assert.ThrowsAnyAsync<Exception>(() => SearchAsync(Source, 5, "sapiens"));
        await reference.LoadAsync("species", "ms_unique_vocabularies", "unimod", "system");
        Assert.Equal(["Homo sapiens"], await SearchAsync(Source, 5, "sapiens"));
        Assert.Equal(["Homo sapiens"], await SearchAsync(Standalone, 5, "sapiens"));
        Assert.Equal(["NT=LTQ Orbitrap;AC=MS:1000449"], await SearchAsync(Source, 6, "ltq"));
        Assert.Equal(["Phospho", "Phospho", "Phospho"], await SearchAsync(Source, 7, "phospho"));
    }

    [Fact]
    public async Task ImportedColumnTemplatesAddTheirRules()
    {
        var organism = Column(5, "characteristics[organism]");
        organism.Value = "hobbit";
        await SaveTableAsync(organism);
        var page = RecordPage.For(Source, new RecordLink.MetadataTable(2));
        await reference.LoadAsync("species");
        Assert.Null((await page.LoadAsync([], Cancellation))!.Sheet!.Columns[0].Cells[0].Problem);
        await reference.LoadAsync("system");
        Assert.Equal("Not found in species ontology", (await page.LoadAsync([], Cancellation))!.Sheet!.Columns[0].Cells[0].Problem);
    }

    [Fact]
    public async Task AColumnIsAddedFromTheImportedTemplates()
    {
        await SaveTableAsync();
        await reference.LoadAsync("system");
        var form = await new RecordEditor(Source).OpenAsync(new RecordEdit.AddMetadataColumn(2), Cancellation);
        var search = Assert.IsType<TextField>(form.Fields[0]).Search!;
        Assert.Empty(await search("or", Cancellation));
        var found = Assert.Single(await search("organ", Cancellation));
        Assert.Equal(("characteristics[organism]", "base"), (found.Value, found.Detail));
        var values = form.CreateValues();
        values["column"] = found.Value;
        await form.SubmitAsync(values, Cancellation);
        var added = await harness.ReadAsync(context => context.MetadataColumns.SingleAsync(Cancellation));
        Assert.Equal((-1, "characteristics[organism]", "species"), (added.ServerId, added.Name, added.OntologyType));
        Assert.Equal(OutboxOperationType.AddMetadataColumn, (await harness.ReadAsync(context => context.OutboxEntries.SingleAsync(Cancellation))).OperationType);
    }

    [Fact]
    public async Task TheBrowserGroupsResultsByDatabase()
    {
        await reference.LoadAsync("species", "ncbi_taxonomy", "uberon");
        var browser = new OntologyBrowser(reference.Store, reference.Preferences, Standalone);
        Assert.False(browser.CanSearchOnline);
        Assert.Equal(["NCBI Taxonomy (2)", "Species (1)"], (await browser.SearchAsync("homo", false, OntologyMatch.StartsWith, Cancellation)).Select(group => group.Title));
        Assert.Empty(await browser.SearchAsync("h", false, OntologyMatch.Contains, Cancellation));
        Assert.Equal(["Species", "NCBI Taxonomy", "Uberon Anatomy"], (await browser.DatabasesAsync(false, Cancellation)).Where(database => database.IsChosen).Select(database => database.Name));
        browser.Choose(false, ["species"]);
        browser = new OntologyBrowser(reference.Store, reference.Preferences, Standalone);
        Assert.Equal(["Species (1)"], (await browser.SearchAsync("homo", false, OntologyMatch.StartsWith, Cancellation)).Select(group => group.Title));
        Assert.All(await browser.DatabasesAsync(true, Cancellation), database => Assert.True(database is { IsAvailable: true, IsChosen: true }));
    }

    [Fact]
    public async Task TheBrowserSearchesTheServer()
    {
        harness.On("GET ontology/search/suggest/", (request, _) =>
        {
            var query = request.RequestUri!.Query;
            Assert.Contains("match=startswith", query, StringComparison.Ordinal);
            return query.Contains("type=unimod", StringComparison.Ordinal)
                ? StubHandler.Json("""
                    {"suggestions": [{"id": "21", "value": "Phospho", "display_name": "Phospho", "ontology_type": "unimod", "full_data": {
                     "accession": "UNIMOD:21", "name": "Phospho", "delta_mono_mass": "79.966331", "delta_composition": "H O(3) P",
                     "specifications": {"1": {"site": "Y", "position": "Anywhere", "classification": "Post-translational", "hidden": "0"}}}}]}
                    """)
                : query.Contains("type=chebi", StringComparison.Ordinal) ? StubHandler.Json("{}", HttpStatusCode.BadRequest)
                : StubHandler.Json("""{"suggestions": []}""");
        });
        var browser = new OntologyBrowser(reference.Store, reference.Preferences, Source);
        var term = Assert.Single(Assert.Single(await browser.SearchAsync("phos", true, OntologyMatch.StartsWith, Cancellation)).Terms);
        Assert.Equal("Δ79.966331", OntologyTermText.BadgeOf(term));
        Assert.Equal(["Overview", "Mass", "Specifications"], OntologyTermText.Describe(term).Select(section => section.Title));
        harness.On("GET ontology/search/suggest/", (_, _) => SyncHarness.NoConnection());
        await Assert.ThrowsAnyAsync<Exception>(() => browser.SearchAsync("phos", true, OntologyMatch.StartsWith, Cancellation));
    }

    [Fact]
    public async Task ATermIsDescribed()
    {
        await reference.LoadAsync("chebi", "unimod", "ncbi_taxonomy");
        var water = Assert.Single(await reference.Store.SearchAsync(new("chebi"), "water", OntologyMatch.Contains, cancellationToken: Cancellation));
        Assert.Equal("An oxygen hydride.\nSynonyms: H2O\nH2O", OntologyTermText.SummaryOf(water));
        Assert.Equal(["Overview", "Definition", "Properties", "Structure", "Synonyms"], OntologyTermText.Describe(water).Select(section => section.Title));
        var phospho = Assert.Single(await reference.Store.SearchAsync(new("unimod"), "phos", OntologyMatch.Contains, cancellationToken: Cancellation));
        Assert.Equal(["Overview", "Definition", "Mass", "Specifications"], OntologyTermText.Describe(phospho).Select(section => section.Title));
        var human = (await reference.Store.SearchAsync(new("ncbi_taxonomy"), "9606", OntologyMatch.Contains, cancellationToken: Cancellation))[0];
        Assert.Equal(
            ["Scientific Name: Homo sapiens", "Common Name: human", "Rank: species", "Parent Taxon ID: 9605"],
            OntologyTermText.Describe(human)[0].Items.Cast<FieldItem>().Select(field => $"{field.Label}: {field.Value}"));
    }

    private static CachedMetadataColumn Column(long id, string name) =>
        new() { ServerId = id, MetadataTableServerId = 2, Name = name, Type = name.Split('[')[0], ColumnPosition = (int)id };

    private static async Task<TextField> FieldAsync(SdrfDocumentEditor editor, string column) =>
        Assert.IsType<TextField>((await editor.OpenAsync(new RecordEdit.EditColumnValue(IdOf(editor, column)), Cancellation)).Fields[0]);

    private static async Task<IEnumerable<string>> SuggestAsync(SdrfDocumentEditor editor, string column, string text)
    {
        var found = await (await FieldAsync(editor, column)).Search!(text, Cancellation);
        Assert.All(found, option => Assert.Equal(option.Value, option.Label));
        return found.Select(option => $"{option.Value} ({option.Detail})");
    }

    private static long IdOf(SdrfDocumentEditor editor, string column) =>
        editor.Page.Documents!.All.Single().Columns.First(candidate => candidate.Name == column).Id;

    private static async Task SetAsync(SdrfDocumentEditor editor, string column, string value)
    {
        var form = await editor.OpenAsync(new RecordEdit.EditColumnValue(IdOf(editor, column)), Cancellation);
        var values = form.CreateValues();
        values["value"] = value;
        await form.SubmitAsync(values, Cancellation);
    }

    private static async Task<IEnumerable<string>> ProblemsAsync(SdrfDocumentEditor editor)
    {
        var table = (await editor.Page.LoadAsync([], Cancellation))!.Sheet!;
        return new[] { "organism", "organism part", "disease" }.Select(title => table.Columns.First(column => column.Title == title).Cells[0].Problem ?? "");
    }

    private static async Task<IEnumerable<string>> SearchAsync(BrowseSource source, long column, string text)
    {
        var form = await new RecordEditor(source).OpenAsync(new RecordEdit.EditColumnValue(column), Cancellation);
        return (await Assert.IsType<TextField>(form.Fields[0]).Search!(text, Cancellation)).Select(option => option.Value);
    }

    private SdrfDocument Document() => documents.Create(SdrfTemplates.All.First(template => template.Id == "ms-proteomics-human"), "Digest", 2);

    private Task SaveTableAsync(params CachedMetadataColumn[] columns) =>
        harness.SaveAsync([new CachedMetadataTable { ServerId = 2, Name = "Slides", SampleCount = 2, CanEdit = true }, .. columns]);
}

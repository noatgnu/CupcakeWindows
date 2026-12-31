using Cupcake.Core.Browsing;
using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Editing;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Cupcake.Core.Tests.Browsing;
using Cupcake.Core.Tests.Sync;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Cupcake.Core.Tests.Editing;

public sealed class MetadataToolTests : IDisposable
{
    private const string TableJson =
        """
        {"id": 2, "name": "Slides", "sample_count": 4, "version": "1.0", "is_published": false, "can_edit": true,
         "columns": [{"id": 5, "name": "characteristics[organism]", "type": "characteristics", "column_position": 5, "value": "mouse", "not_applicable": false,
          "not_available": false, "mandatory": false, "hidden": false, "readonly": false, "staff_only": false, "modifiers": [], "updated_at": "2026-02-01T00:00:00Z"}]}
        """;

    private const string PoolJson =
        """
        {"id": 9, "pool_name": "Pool A", "pool_description": "", "pooled_only_samples": [1, 2, 3], "pooled_and_independent_samples": [4],
         "is_reference": true, "sdrf_value": "SN=a", "metadata_table": 2, "total_samples": 4,
         "metadata_columns": [{"id": 50, "name": "characteristics[organism]", "type": "characteristics", "value": "human", "not_applicable": false,
          "not_available": false, "mandatory": false, "hidden": false, "readonly": false, "staff_only": false, "modifiers": []}]}
        """;

    private static readonly RecordLink Pools = new RecordLink.SamplePools(2);
    private readonly SyncHarness harness = new();
    private readonly CachedMetadataTable table = new() { ServerId = 2, Name = "Slides", SampleCount = 4, CanEdit = true };
    private readonly CachedMetadataColumn organism = Column(5, "characteristics[organism]", "human");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private BrowseSource Source => new(harness.Notebook, harness.Sync, () => false, new FixedClock(DateTimeOffset.UnixEpoch));

    public void Dispose() => harness.Dispose();

    [Fact]
    public async Task AutofillWritesTheSampleNumberOrCountsUp()
    {
        await SaveAsync(table, organism);
        var (form, values) = await OpenAsync(new RecordEdit.AutofillColumn(5));
        Assert.Equal("4 samples will be filled", form.Preview!(values).Summary);
        values["text"] = "{n}-{index}-{sample_index}";
        values["samples"] = "2, 4";
        var edit = (await form.SubmitAsync(values, Cancellation)).ToApply!;
        Assert.Equal([(2, "human", "2-2-2"), (4, "human", "4-4-4")], edit.Columns[0].Samples.Select(change => (change.Sample, change.Before, change.After)));
        values["mode"] = "range";
        (values["start"], values["increment"]) = (10.0, -5.0);
        Assert.Equal(["10", "5"], (await form.SubmitAsync(values, Cancellation)).ToApply!.Columns[0].Samples.Select(change => change.After));
        values["start"] = 1.5;
        Assert.Equal("Start value and increment have to be whole numbers.", form.ProblemWith(values));
        (values["start"], values["samples"]) = (1.0, "9");
        Assert.Equal("Enter sample numbers from 1 to 4.", form.ProblemWith(values));
        Assert.Empty(harness.Requests);
    }

    [Fact]
    public async Task CombinationsAreFilledInByTheServer()
    {
        var locked = Column(7, "comment[locked]", "");
        locked.Readonly = true;
        await SaveAsync(table, organism, Column(6, "comment[label]", ""), locked);
        harness.On("POST metadata-tables/2/advanced_autofill/", """{"status": "success", "samples_modified": 4, "columns_modified": 2}""")
            .On("GET metadata-tables/2/", TableJson);
        var (form, values) = await OpenAsync(new RecordEdit.AutofillColumn(5));
        Assert.Equal(["5", "6"], Assert.IsType<VariationsField>(form.Fields.Single(field => field.Key == "variations")).Columns.Select(column => column.Id));
        values["mode"] = "combinations";
        values["target"] = 5.0;
        Assert.Equal("Target sample count has to be a whole number from 1 to 4.", form.ProblemWith(values));
        values["target"] = 4.0;
        Assert.Equal("Add at least one variation.", form.ProblemWith(values));
        Assert.Equal("Choose a column for every variation.", Problem(new AutofillVariation()));
        Assert.Equal("Enter at least one value in every list.", Problem(new AutofillVariation("5", VariationKind.List) { Values = " , " }));
        Assert.StartsWith("A range needs", Problem(new AutofillVariation("5") { Start = 3, End = 2 }), StringComparison.Ordinal);
        Assert.Equal("Each column can only have one variation.", Problem(new AutofillVariation("5"), new AutofillVariation("5")));
        Assert.StartsWith("These variations make too many", Problem(new AutofillVariation("5") { End = 2e9 }), StringComparison.Ordinal);
        Assert.StartsWith("These variations make too many", Problem(new AutofillVariation("5") { End = 1000 }, new AutofillVariation("6") { End = 1000 }), StringComparison.Ordinal);
        Assert.Null(Problem(new AutofillVariation("5") { End = 2 }, new AutofillVariation("6", VariationKind.List) { Values = "TMT126, TMT127N" }));
        Assert.Equal(new EditReport("Autofill Complete", "Modified 4 samples across 2 columns."), (await form.SubmitAsync(values, Cancellation)).Report);
        Assert.Equal(
            """{"template_samples":[1],"target_sample_count":4,"variations":[{"column_id":5,"type":"range","start":1,"end":2,"step":1},{"column_id":6,"type":"list","values":["TMT126","TMT127N"]}],"fill_strategy":"cartesian_product"}""",
            harness.Requests[0].Body);

        string? Problem(params AutofillVariation[] variations)
        {
            values["variations"] = new RowList<AutofillVariation>(variations);
            return form.ProblemWith(values);
        }
    }

    [Fact]
    public async Task AColumnValueIsReplacedOnTheServer()
    {
        await SaveAsync(table, organism);
        harness.On(
                "POST metadata-columns/5/replace_value/",
                """
                {"message": "ok", "old_value": "human", "new_value": "mouse", "default_value_updated": false, "modifiers_merged": 0, "modifiers_deleted": 0,
                 "samples_reverted_to_default": 0, "pool_columns_updated": 1}
                """)
            .On("GET metadata-tables/2/", (_, _) => StubHandler.Json(
                harness.Requests.Any(request => request.Route.StartsWith("POST", StringComparison.Ordinal)) ? TableJson : TableJson.Replace("mouse", "human", StringComparison.Ordinal)));
        var (form, values) = await OpenAsync(new RecordEdit.ReplaceColumnValue(5));
        (values["find"], values["replace"]) = ("human", "human");
        Assert.Equal("Both values are the same.", form.ProblemWith(values));
        values["replace"] = "mouse";
        Assert.Equal(
            new EditReport("Replace Complete", "4 samples updated, 1 pool value updated."),
            (await form.SubmitAsync(values, Cancellation)).Report);
        Assert.Equal("""{"old_value":"human","new_value":"mouse","update_pools":true}""", harness.Requests[1].Body);
        Assert.Equal("mouse", await harness.ReadAsync(context => context.MetadataColumns.Where(row => row.ServerId == 5).Select(row => row.Value).SingleAsync(Cancellation)));
    }

    [Fact]
    public async Task ServerToolsWaitForUnsentEdits()
    {
        await SaveAsync(table, organism);
        var (edit, value) = await OpenAsync(new RecordEdit.EditColumnValue(5));
        value["value"] = "rat";
        await edit.SubmitAsync(value, Cancellation);
        var (form, values) = await OpenAsync(new RecordEdit.ReplaceColumnValue(5));
        (values["find"], values["replace"]) = ("rat", "mouse");
        var problem = await Assert.ThrowsAsync<SyncException>(() => form.SubmitAsync(values, Cancellation));
        Assert.Equal("Some of these values are still waiting to sync. Try again after they have been sent.", problem.Message);
        Assert.Empty(harness.Requests);
    }

    [Fact]
    public async Task PoolsAreShownWithTheirValuesAndEdited()
    {
        await SaveAsync(table, organism, new CachedSamplePool { ServerId = 8, MetadataTableServerId = 2, PoolName = "Gone" });
        harness.On("GET sample-pools/", $$"""{"count": 1, "next": null, "previous": null, "results": [{{PoolJson}}]}""")
            .On("GET metadata-tables/2/", TableJson)
            .On("POST sample-pools/", PoolJson)
            .On("PATCH sample-pools/9/", PoolJson)
            .On("DELETE sample-pools/9/", "");
        var page = RecordPage.For(Source, Pools);
        await page.RefreshAsync([], false, Cancellation);
        var shown = (await page.LoadAsync([], Cancellation))!;
        var entry = Assert.IsType<EntryItem>(Assert.Single(shown.Sections[0].Items));
        Assert.Equal(("Pool A", "4 samples", "Only in this pool: 1-3\nAlso on their own: 4"), (entry.Title, entry.Detail, entry.Text));
        Assert.Equal("Reference", Assert.Single(entry.Badges).Text);
        Assert.Equal(new FieldItem("characteristics[organism]", "human"), Assert.Single(shown.Sections[1].Items));

        var (form, values) = await OpenAsync(new RecordEdit.NewSamplePool(2));
        values["name"] = "Pool B";
        Assert.Equal("Enter the samples in this pool.", form.ProblemWith(values));
        values["pooledOnly"] = "1-3, 5";
        Assert.StartsWith("Enter sample numbers from 1 to 4", form.ProblemWith(values), StringComparison.Ordinal);
        (values["pooledOnly"], values["independent"]) = ("3, 1-2", "2");
        Assert.Equal("A sample can't be in both lists.", form.ProblemWith(values));
        values["independent"] = "4";
        await form.SubmitAsync(values, Cancellation);
        Assert.Contains(harness.Requests, request => request.Body ==
            """{"metadata_table":2,"pool_name":"Pool B","pool_description":"","pooled_only_samples":[1,2,3],"pooled_and_independent_samples":[4],"is_reference":false}""");

        (form, values) = await OpenAsync(new RecordEdit.EditSamplePool(9));
        Assert.Equal(("1-3", "4", true), (values.Text("pooledOnly"), values.Text("independent"), values.IsOn("reference")));
        await form.SubmitAsync(values, Cancellation);
        (form, values) = await OpenAsync(new RecordEdit.DeleteSamplePool(9));
        Assert.True(form.IsDestructive);
        await form.SubmitAsync(values, Cancellation);
    }

    [Fact]
    public async Task ALockedTableOnlyShowsItsPools()
    {
        table.IsLocked = true;
        await SaveAsync(table, new CachedSamplePool { ServerId = 9, MetadataTableServerId = 2, PoolName = "Pool A", TotalSamples = 1 });
        var page = (await RecordPage.For(Source, Pools).LoadAsync([], Cancellation))!;
        Assert.Empty(page.Sections[0].Edits);
        Assert.Empty(Assert.IsType<EntryItem>(page.Sections[0].Items[0]).Edits);
        var problem = await Assert.ThrowsAsync<SyncException>(() => OpenAsync(new RecordEdit.EditSamplePool(9)));
        Assert.Equal("You can't edit this table.", problem.Message);
        Assert.Contains("Sample Pools (1)", (await RecordPage.For(Source, new RecordLink.MetadataTable(2)).LoadAsync([], Cancellation))!.Edits.Select(option => option.Label));
    }

    [Theory]
    [InlineData("1-3, 5", true, "1-3, 5")]
    [InlineData("5,4 , 1", true, "1, 4-5")]
    [InlineData("", true, "")]
    [InlineData("3-1", false, null)]
    [InlineData("0", false, null)]
    [InlineData("6", false, null)]
    [InlineData("1-2-3", false, null)]
    [InlineData("one", false, null)]
    public void SampleNumbersAreChecked(string text, bool isValid, string? written)
    {
        Assert.Equal(isValid, SampleIndexes.TryRead(text, 5, out var samples));
        if (written is not null)
        {
            Assert.Equal(written, SampleIndexes.Write(samples));
        }
    }

    private static CachedMetadataColumn Column(long id, string name, string value) => new()
    {
        ServerId = id, MetadataTableServerId = 2, Name = name, Type = "characteristics", Value = value, ColumnPosition = (int)id,
        UpdatedAt = "2026-01-01T00:00:00Z",
    };

    private async Task<(EditForm Form, FormValues Values)> OpenAsync(RecordEdit edit)
    {
        var form = await new RecordEditor(Source).OpenAsync(edit, Cancellation);
        return (form, form.CreateValues());
    }

    private Task SaveAsync(params object[] rows) => harness.SaveAsync([new InstanceMetadata { CurrentUserId = 3 }, .. rows]);
}

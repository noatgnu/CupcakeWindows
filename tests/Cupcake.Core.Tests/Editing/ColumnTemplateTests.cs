using System.Net;
using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Tests.Browsing;
using Cupcake.Core.Tests.Sync;
using Xunit;

namespace Cupcake.Core.Tests.Editing;

public sealed class ColumnTemplateTests : IDisposable
{
    private const string Mine = "GET column-templates/my_templates/";
    private readonly SyncHarness harness = new();
    private bool worksOffline;

    public ColumnTemplateTests()
    {
        Source = new BrowseSource(harness.Notebook, harness.Sync, () => worksOffline, new FixedClock(DateTimeOffset.UnixEpoch));
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private BrowseSource Source { get; }

    public void Dispose() => harness.Dispose();

    [Fact]
    public async Task MyTemplatesAreSearchedFilteredAndSorted()
    {
        await harness.SaveAsync(new CachedLabGroup { ServerId = 5, Name = "Proteomics", IsMember = true });
        harness.On(Mine, $"[{Template(1, "Strain", "b")}, {Template(2, "buffer", "c", "group", 5)}, {Template(3, "Tissue", "a", "public")}]");
        var page = RecordPage.For(Source, new RecordLink.ColumnTemplates());
        Assert.Contains("can reach the server", Assert.Single((await page.LoadAsync([], Cancellation))!.Sections).EmptyMessage, StringComparison.Ordinal);
        await page.RefreshAsync([], false, Cancellation);
        Assert.Equal(["buffer", "Strain", "Tissue"], await ListAsync([]));
        Assert.Equal(["Tissue", "Strain", "buffer"], await ListAsync(new DetailChoices { ["descending"] = 1 }));
        Assert.Equal(["Tissue", "Strain", "buffer"], await ListAsync(new DetailChoices { ["sort"] = 1 }));
        Assert.Equal(["Tissue"], await ListAsync(new DetailChoices { ["visibility"] = 3 }));
        Assert.Equal(["buffer"], await ListAsync(new DetailChoices { ["labGroup"] = 1 }));
        Assert.Equal(["Strain"], await ListAsync(new DetailChoices { Search = " STR " }));
        Assert.Equal("No templates match these filters.", (await page.LoadAsync(new DetailChoices { Search = "x" }, Cancellation))!.Sections[0].EmptyMessage);

        async Task<IEnumerable<string>> ListAsync(DetailChoices choices) =>
            (await page.LoadAsync(choices, Cancellation))!.Sections[0].Items.Cast<EntryItem>().Select(entry => entry.Title);
    }

    [Fact]
    public async Task OnlyWhatTheServerAllowsIsOffered()
    {
        harness.On(Mine, $"[{Template(1, "Own", "a")}, {Template(2, "Other", "b", canEdit: false)}]");
        var page = RecordPage.For(Source, new RecordLink.ColumnTemplates());
        await page.RefreshAsync([], false, Cancellation);
        var entries = (await page.LoadAsync([], Cancellation))!.Sections[0].Items;
        Assert.Equal(["Duplicate"], entries[0].Edits.Select(option => option.Label));
        Assert.Equal(["Edit", "Duplicate", "Share", "Delete"], entries[1].Edits.Select(option => option.Label));
    }

    [Fact]
    public async Task GroupedSearchAsksOnceAndReportsAProblem()
    {
        const string Route = "GET column-templates/grouped_by_column/";
        harness.On(Mine, "[]").On(Route, $$"""
            {"count": 30, "next": null, "results": [
                {"column_name": "organism", "column_type": "characteristics", "schema_count": 3, "schemas": ["human"], "template_ids": [1], "sample_template": {{Template(1, "Organism", "organism")}}}]}
            """);
        var page = RecordPage.For(Source, new RecordLink.ColumnTemplates());
        var choices = new DetailChoices { ["view"] = 1, Search = "or" };
        Assert.Contains("at least 3", (await page.LoadAsync(choices, Cancellation))!.Sections[0].EmptyMessage, StringComparison.Ordinal);
        Assert.Empty(harness.Requests);
        choices.Search = "organ";
        await page.LoadAsync(choices, Cancellation);
        var section = (await page.LoadAsync(choices, Cancellation))!.Sections[0];
        Assert.Single(harness.Requests);
        Assert.Equal("Results (first 1 of 30)", section.Title);
        var link = Assert.IsType<LinkItem>(Assert.Single(section.Items));
        Assert.Equal(new RecordLink.ColumnTemplateGroup("organism", "characteristics"), link.Link);
        Assert.Equal("organism · 3 templates", link.Detail);

        harness.On(Route, """{"detail": "Busy."}""", HttpStatusCode.ServiceUnavailable);
        choices.Search = "organism";
        Assert.NotEqual("No matching columns found.", (await page.LoadAsync(choices, Cancellation))!.Sections[0].EmptyMessage);
        worksOffline = true;
        choices.Search = "organisms";
        Assert.Contains("can reach the server", (await page.LoadAsync(choices, Cancellation))!.Sections[0].EmptyMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AGroupListsOnlyItsOwnColumn()
    {
        harness.On("GET column-templates/", SyncHarness.Page(Template(1, "One", "organism"), Template(2, "Two", "organism part")));
        var page = RecordPage.For(Source, new RecordLink.ColumnTemplateGroup("organism", "characteristics"));
        await page.RefreshAsync([], false, Cancellation);
        Assert.Equal("One", Assert.IsType<EntryItem>(Assert.Single((await page.LoadAsync([], Cancellation))!.Sections[0].Items)).Title);
    }

    [Fact]
    public async Task EmptiedFieldsAreClearedAndAGlobalTemplateStaysGlobal()
    {
        harness.On("GET column-templates/1/", Template(1, "Strain", "strain", "global")).On("PATCH column-templates/1/", Template(1, "Strain", "strain", "global"));
        await RunAsync(new RecordEdit.EditColumnTemplate(1), ("description", ""), ("tags", " a, ,b "));
        var body = harness.Requests.Single(request => request.Route == "PATCH column-templates/1/").Body;
        Assert.Contains("\"description\":null", body, StringComparison.Ordinal);
        Assert.Contains("\"visibility\":\"global\"", body, StringComparison.Ordinal);
        Assert.Contains("\"tags\":[\"a\",\"b\"]", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheFormChecksTheLabGroupAndThePosition()
    {
        await harness.SaveAsync(new CachedLabGroup { ServerId = 5, Name = "Proteomics", IsMember = true });
        harness.On("POST column-templates/", Template(1, "Strain", "strain"));
        var form = await OpenAsync(new RecordEdit.NewColumnTemplate());
        var values = form.CreateValues();
        values["name"] = values["columnName"] = "strain";
        Assert.Null(form.ProblemWith(values));
        values["visibility"] = "group";
        Assert.Equal("Choose a lab group.", form.ProblemWith(values));
        values["labGroup"] = "5";
        Assert.Null(form.ProblemWith(values));
        values["position"] = 1.5;
        Assert.Contains("whole number", form.ProblemWith(values), StringComparison.Ordinal);
        values["position"] = 2.0;
        await form.SubmitAsync(values, Cancellation);
        var body = Assert.Single(harness.Requests).Body;
        Assert.Contains("\"lab_group\":5", body, StringComparison.Ordinal);
        Assert.Contains("\"default_position\":2", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DefaultValuesAreSuggestedFromTheOntologyThatWasTyped()
    {
        var query = "";
        harness.On("GET ontology/search/suggest/", (request, _) =>
        {
            query = Uri.UnescapeDataString(request.RequestUri!.Query);
            return StubHandler.Json("""{"suggestions": []}""", HttpStatusCode.OK);
        });
        var form = await OpenAsync(new RecordEdit.NewColumnTemplate());
        var field = form.Fields.OfType<TextField>().Single(field => field.Key == "defaultValue");
        var values = form.CreateValues();
        Assert.Empty(await field.SearchWith!(values, "homo", Cancellation));
        Assert.Empty(harness.Requests);
        values["ontology"] = "species";
        await field.SearchWith(values, "homo", Cancellation);
        Assert.Equal("?q=homo&type=species&limit=10", query);
    }

    [Fact]
    public async Task AChangeMadeElsewhereReloadsTheList()
    {
        harness.On(Mine, "[]").On("DELETE column-templates/4/", (_, _) => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = RecordPage.For(Source, new RecordLink.ColumnTemplates());
        await page.RefreshAsync([], false, Cancellation);
        harness.On(Mine, $"[{Template(1, "Strain", "strain")}]");
        Assert.Empty((await page.LoadAsync([], Cancellation))!.Sections[0].Items);
        await RunAsync(new RecordEdit.DeleteColumnTemplate(4, "Old"));
        Assert.Single((await page.LoadAsync([], Cancellation))!.Sections[0].Items);
    }

    private static string Template(long id, string name, string column, string visibility = "private", long? group = null, bool canEdit = true) => $$"""
        {"id": {{id}}, "name": "{{name}}", "description": "About", "column_name": "{{column}}", "column_type": "characteristics", "is_system_template": false,
         "visibility": "{{visibility}}", "lab_group": {{group?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "null"}},
         "can_edit": {{(canEdit ? "true" : "false")}}, "can_delete": {{(canEdit ? "true" : "false")}}}
        """;

    private Task<EditForm> OpenAsync(RecordEdit edit) => new RecordEditor(Source).OpenAsync(edit, Cancellation);

    private async Task RunAsync(RecordEdit edit, params (string Key, object? Value)[] changes)
    {
        var form = await OpenAsync(edit);
        var values = form.CreateValues();
        foreach (var (key, value) in changes)
        {
            values[key] = value;
        }

        await form.SubmitAsync(values, Cancellation);
    }
}

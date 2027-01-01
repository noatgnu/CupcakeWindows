using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Xunit;

namespace Cupcake.Core.Tests.Backend;

public sealed partial class EditScenario
{
    private const string Cage = "characteristics[template cage]";

    public static Task RunTemplatesAsync(BackendContext backend) => RunAsync(backend, scenario => scenario.TemplatesAsync());

    private async Task TemplatesAsync()
    {
        var list = new RecordLink.ColumnTemplates();
        await EditAsync(
            new RecordEdit.NewColumnTemplate(),
            ("name", "Cage"), ("description", "Where it lived"), ("category", "Husbandry"), ("tags", "mouse, housing"), ("columnName", Cage),
            ("ontology", "species"), ("defaultValue", "A1"), ("position", 3.0));
        var entry = await TemplateAsync("Cage");
        Assert.Equal($"{Cage} · Private", entry.Detail);

        await ChooseAsync(entry, "Edit", ("description", ""), ("ontology", ""), ("position", null), ("visibility", "public"));
        var form = await FormAsync((await TemplateAsync("Cage")).Edits.Single(option => option.Label == "Edit").Edit);
        var values = form.CreateValues();
        Assert.Equal(["", "", "A1", "Husbandry", "mouse, housing"], new[] { "description", "ontology", "defaultValue", "category", "tags" }.Select(values.Text));
        Assert.Null(values.Number("position"));
        Assert.Equal("public", values.Choice("visibility"));

        await ChooseAsync(await TemplateAsync("Cage"), "Duplicate");
        Assert.Equal($"{Cage} · Private", (await TemplateAsync("Cage (Copy)")).Detail);

        var page = RecordPage.For(source, list);
        var found = (await page.LoadAsync(new DetailChoices { ["view"] = 1, Search = "template cage" }, backend.CancellationToken))!;
        var group = Assert.IsType<LinkItem>(found.Sections[0].Items.Single(item => item is LinkItem { Title: "Cage" })).Link;
        Assert.Equal(["Cage", "Cage (Copy)"], (await RefreshAsync(group)).Sections[0].Items.Cast<EntryItem>().Select(row => row.Title).Order());

        var shares = Assert.IsType<RecordLink.ColumnTemplateShares>((await ChooseAsync(await TemplateAsync("Cage"), "Share")).Opens);
        var add = Assert.Single((await RefreshAsync(shares)).Sections[0].Edits).Edit;
        var colleague = (await Assert.IsType<PeopleField>((await FormAsync(add)).Fields[0]).Search("colleague", backend.CancellationToken))
            .Single(person => person.Label == "colleague");
        await EditAsync(add, ("people", new RowList<string>([colleague.Id])));
        var share = Assert.IsType<EntryItem>(Assert.Single((await RefreshAsync(shares)).Sections[0].Items));
        Assert.Equal(("colleague", "Use"), (share.Title, share.Detail));
        await ChooseAsync(share, "Change Permission", ("permission", "view"));
        share = Assert.IsType<EntryItem>(Assert.Single((await RefreshAsync(shares)).Sections[0].Items));
        Assert.Equal("View", share.Detail);
        await ChooseAsync(share, "Stop Sharing");
        Assert.Empty((await RefreshAsync(shares)).Sections[0].Items);

        await ChooseAsync(await TemplateAsync("Cage (Copy)"), "Delete");
        await ChooseAsync(await TemplateAsync("Cage"), "Delete");
        Assert.DoesNotContain((await RefreshAsync(list)).Sections[0].Items, item => item is EntryItem row && row.Title.StartsWith("Cage", StringComparison.Ordinal));

        async Task<EntryItem> TemplateAsync(string name) =>
            (await RefreshAsync(list)).Sections[0].Items.Cast<EntryItem>().Single(row => row.Title == name);
    }
}

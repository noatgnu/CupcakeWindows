using System.Net.Http.Headers;
using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Cupcake.Core.Networking.Dtos;
using Xunit;

namespace Cupcake.Core.Tests.Backend;

public sealed partial class EditScenario
{
    private const string Depth = "characteristics[table depth]";

    public static Task RunTablesAsync(BackendContext backend) => RunAsync(backend, scenario => scenario.TablesAsync());

    private async Task TablesAsync()
    {
        var template = await backend.PostAsync<CreateMetadataTableTemplateRequest, MetadataTableTemplateDto>(
            "metadata-table-templates/", new CreateMetadataTableTemplateRequest { Name = "Browser template" });
        await backend.PostAsync<CreateColumnTemplateRequest, MetadataColumnTemplateDto>(
            "column-templates/",
            new CreateColumnTemplateRequest { Name = "Table depth", ColumnName = Depth, ColumnType = "characteristics", DefaultValue = "12 m" });
        var login = await backend.Auth.LoginAsync("colleague", BackendContext.Password, backend.CancellationToken);
        var other = await backend.Client.SendAsync<CreateMetadataTableRequest, MetadataTableDto>(
            HttpMethod.Post, "metadata-tables/", new CreateMetadataTableRequest { Name = "Browser colleague", SampleCount = 2 }, null,
            new AuthenticationHeaderValue("Bearer", login.AccessToken), backend.CancellationToken);
        await sync.SyncAllAsync();
        await SignedInAsync(null);

        var created = await EditAsync(
            new RecordEdit.NewMetadataTable(),
            ("template", template.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)), ("name", "Browser own"), ("samples", 3.0));
        var link = Assert.IsType<RecordLink.MetadataTable>(created.Opens);
        Assert.Equal("Browser own", (await RefreshAsync(link)).Title);
        await EditAsync(new RecordEdit.AddMetadataColumn(link.ServerId), ("column", Depth));

        Assert.Equal(["Browser own"], await ListAsync([]));
        Assert.Equal(["Browser colleague", "Browser own"], await ListAsync(new DetailChoices { ["adminView"] = 1 }));
        Assert.Equal(["Browser own"], await ListAsync(ByColumn("TABLE DEP", "", false)));
        Assert.Empty(await ListAsync(ByColumn("table dep", "", true)));
        Assert.Equal(["Browser own"], await ListAsync(ByColumn("", "12 M", true)));

        var row = (await TablesPageAsync(new DetailChoices { ["adminView"] = 1 })).Sections[0].Items.Cast<LinkItem>().Single(item => item.Title == other.Name);
        Assert.Contains("colleague", row.Detail, StringComparison.Ordinal);
        Assert.Equal("Browser colleague", (await RefreshAsync(row.Link)).Title);
        await ChooseAsync(row, "Edit", ("description", "Checked"), ("locked", true));
        row = (await TablesPageAsync(new DetailChoices { ["adminView"] = 1 })).Sections[0].Items.Cast<LinkItem>().Single(item => item.Title == other.Name);
        Assert.Equal(["Locked"], row.Badges.Select(badge => badge.Text));
        await ChooseAsync(row, "Delete");
        await EditAsync(new RecordEdit.DeleteMetadataTable(link.ServerId, "Browser own"));
        Assert.Empty(await ListAsync(new DetailChoices { ["adminView"] = 1 }));

        static DetailChoices ByColumn(string name, string value, bool isExact)
        {
            var choices = new DetailChoices { ["byColumn"] = 1, ["exact"] = isExact ? 1 : 0 };
            (choices.Texts["columnName"], choices.Texts["columnValue"]) = (name, value);
            return choices;
        }

        async Task<IEnumerable<string>> ListAsync(DetailChoices choices) =>
            (await TablesPageAsync(choices)).Sections[0].Items.Cast<LinkItem>().Select(item => item.Title).Order();

        async Task<DetailPage> TablesPageAsync(DetailChoices choices)
        {
            choices.Search = "Browser";
            var page = RecordPage.For(source, new RecordLink.MetadataTables());
            await page.RefreshAsync(choices, false, backend.CancellationToken);
            return (await page.LoadAsync(choices, backend.CancellationToken))!;
        }
    }
}

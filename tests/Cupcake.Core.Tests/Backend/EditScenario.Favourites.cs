using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Networking.Metadata;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Cupcake.Core.Tests.Backend;

public sealed partial class EditScenario
{
    private const string Strain = "characteristics[favourite strain]";

    public static Task RunFavouritesAsync(BackendContext backend) => RunAsync(backend, scenario => scenario.FavouritesAsync());

    private async Task FavouritesAsync()
    {
        await backend.PostAsync<CreateColumnTemplateRequest, MetadataColumnTemplateDto>(
            "column-templates/", new CreateColumnTemplateRequest { Name = Strain, ColumnName = Strain, ColumnType = "characteristics", DefaultValue = "N2" });
        await backend.PostAsync<CreateMetadataTableTemplateRequest, MetadataTableTemplateDto>(
            "metadata-table-templates/", new CreateMetadataTableTemplateRequest { Name = "Favourite template" });
        var group = await backend.PostAsync<CreateLabGroupRequest, LabGroupDto>("lab-groups/", new CreateLabGroupRequest { Name = "Favourite group" });
        var protocol = await backend.PostAsync<CreateProtocolRequest, ProtocolDto>(
            "protocols/", new CreateProtocolRequest { ProtocolTitle = "Favouring", Enabled = false });
        await sync.SyncAllAsync();
        await SignedInAsync(protocol.Owner);
        var job = Assert.IsType<RecordLink.Job>((await EditAsync(new RecordEdit.NewJob(), ("name", "Favourites"))).Opens);
        await SendAsync();
        var create = SectionOf(await RefreshAsync(job), "Metadata Table").Edits.Single().Edit;
        var template = Assert.IsType<ChoiceField>((await FormAsync(create)).Fields[1]).Options
            .Single(option => option.Label == "Favourite template (personal, 0 columns)");
        await EditAsync(create, ("samples", 2.0), ("template", template.Id));
        var link = Assert.IsType<RecordLink.MetadataTable>(Assert.IsType<LinkItem>(SectionOf(await RefreshAsync(job), "Metadata Table").Items[0]).Link);
        await EditAsync(SectionOf(await RefreshAsync(link), "Columns (0)").Edits.Single().Edit, ("column", Strain));
        var column = (await RefreshAsync(link)).Sheet!.Columns[0].Id;

        var field = Assert.Single((await FormAsync(new RecordEdit.EditColumnValue(column))).Fields.OfType<FavouritesField>());
        await field.AddAsync(FavouriteScope.Personal, null, "CB4856", "Hawaiian", backend.CancellationToken);
        await field.AddAsync(FavouriteScope.LabGroup, group.Id, "JU258", "", backend.CancellationToken);
        await field.AddAsync(FavouriteScope.Global, null, "N2", "Bristol", backend.CancellationToken);
        await ForgetFavouritesAsync();
        await source.Favourites.RefreshAsync(Strain, backend.CancellationToken);
        Assert.Equal(["Hawaiian = CB4856"], await FavouritesAsync(FavouriteScope.Personal));
        Assert.Equal(["JU258 = JU258"], await FavouritesAsync(FavouriteScope.LabGroup, group.Id));
        Assert.Equal(["Bristol = N2"], await FavouritesAsync(FavouriteScope.Global));

        var favourites = new RecordLink.Favourites();
        foreach (var title in new[] { "Hawaiian", "JU258", "Bristol" })
        {
            await ChooseAsync((await StrainsAsync()).Single(row => row.Title == title), "Delete");
        }

        await ForgetFavouritesAsync();
        Assert.Empty(await StrainsAsync());

        async Task<IEnumerable<EntryItem>> StrainsAsync() => (await RefreshAsync(favourites)).Sections
            .SelectMany(section => section.Items)
            .OfType<EntryItem>()
            .Where(row => row.Detail.StartsWith(Strain, StringComparison.Ordinal));
    }

    private async Task ForgetFavouritesAsync()
    {
        using var context = notebook.CreateContext();
        await context.FavouriteMetadataOptions.ExecuteDeleteAsync(backend.CancellationToken);
    }

    private async Task<IEnumerable<string>> FavouritesAsync(FavouriteScope scope, long? group = null) =>
        (await source.Favourites.ListAsync(scope, group, Strain, backend.CancellationToken)).Select(row => $"{row.Label} = {row.Value}");
}

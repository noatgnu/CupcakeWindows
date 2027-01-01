using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Cupcake.Core.Networking.Dtos;
using Xunit;

namespace Cupcake.Core.Tests.Backend;

public sealed partial class EditScenario
{
    private const string Anchor = "characteristics[schema anchor]";
    private const string Shared = "characteristics[schema shared]";
    private const string Elsewhere = "characteristics[schema elsewhere]";

    public static Task RunSchemasAsync(BackendContext backend) => RunAsync(backend, scenario => scenario.SchemasAsync());

    private async Task SchemasAsync()
    {
        var schemas = (await backend.GetAsync<IReadOnlyList<ServerSchemaDto>>("metadata-table-templates/available_schemas/"))
            .ToDictionary(schema => schema.Name, schema => schema.Id);
        var anchor = await ColumnTemplateAsync(Anchor, "human");
        await ColumnTemplateAsync(Shared, "base");
        var shared = await ColumnTemplateAsync(Shared, "human");
        await ColumnTemplateAsync(Shared, "plants");
        await ColumnTemplateAsync(Elsewhere, "base");
        var elsewhere = await ColumnTemplateAsync(Elsewhere, "plants");
        var template = await backend.PostAsync<CreateMetadataTableTemplateRequest, MetadataTableTemplateDto>(
            "metadata-table-templates/", new CreateMetadataTableTemplateRequest { Name = "Human template" });
        await backend.PostAsync<AddTemplateColumnRequest, AddTemplateColumnResponse>(
            $"metadata-table-templates/{template.Id}/add_column/",
            new AddTemplateColumnRequest { ColumnData = new AddColumnDataRequest { Name = Anchor, Type = "characteristics", TemplateId = anchor } });
        var protocol = await backend.PostAsync<CreateProtocolRequest, ProtocolDto>(
            "protocols/", new CreateProtocolRequest { ProtocolTitle = "Schemas", Enabled = false });
        await sync.SyncAllAsync();
        await SignedInAsync(protocol.Owner);

        var job = Assert.IsType<RecordLink.Job>((await EditAsync(new RecordEdit.NewJob(), ("name", "Schemas"))).Opens);
        await SendAsync();
        var create = SectionOf(await RefreshAsync(job), "Metadata Table").Edits.Single().Edit;
        var choice = Assert.IsType<ChoiceField>((await FormAsync(create)).Fields[1]).Options
            .Single(option => option.Label.StartsWith("Human template", StringComparison.Ordinal));
        await EditAsync(create, ("samples", 2.0), ("template", choice.Id));
        var link = Assert.IsType<RecordLink.MetadataTable>(Assert.IsType<LinkItem>(SectionOf(await RefreshAsync(job), "Metadata Table").Items[0]).Link);
        var add = SectionOf(await RefreshAsync(link), "Columns (1)").Edits.Single().Edit;

        var search = Assert.IsType<TextField>((await FormAsync(add)).Fields[0]).Search!;
        Assert.Equal(("human", "base, plants"), (await DetailAsync(Shared), await DetailAsync(Elsewhere)));
        Assert.Null((await EditAsync(add, ("column", Shared))).Next);

        var next = (await EditAsync(add, ("column", Elsewhere))).Next!;
        var versions = Assert.IsType<ChoiceField>(Assert.Single(next.Fields)).Options;
        Assert.Equal(["base", "plants"], versions.Select(version => version.Label));
        var values = next.CreateValues();
        values["version"] = versions[1].Id;
        await next.SubmitAsync(values, backend.CancellationToken);

        var table = await backend.GetAsync<MetadataTableDto>($"metadata-tables/{link.ServerId}/");
        Assert.Equal(
            [(Anchor, anchor), (Elsewhere, elsewhere), (Shared, shared)],
            table.Columns.Select(column => (column.Name, column.Template!.Value)).OrderBy(column => column.Name, StringComparer.Ordinal));

        async Task<string> DetailAsync(string name) => Assert.Single(await search(name, backend.CancellationToken)).Detail;

        async Task<long> ColumnTemplateAsync(string name, string schema) =>
            (await backend.PostAsync<object, MetadataColumnTemplateDto>(
                "column-templates/", new { name, column_name = name, column_type = "characteristics", schema = schemas[schema], source_schema = schema })).Id;
    }
}

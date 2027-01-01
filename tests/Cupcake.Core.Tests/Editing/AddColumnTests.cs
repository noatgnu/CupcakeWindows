using System.Net;
using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Cupcake.Core.Tests.Browsing;
using Cupcake.Core.Tests.Sync;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Cupcake.Core.Tests.Editing;

public sealed class AddColumnTests : IDisposable
{
    private const string Add = "POST metadata-tables/2/add_column_with_auto_reorder/";
    private const string Organism = "characteristics[organism]";
    private readonly SyncHarness harness = new();

    public AddColumnTests()
    {
        harness.On("GET metadata-tables/2/", Table(Column(5, 11)))
            .On(Add, $$"""{"message": "ok", "column": {{Column(6, 21)}}}""")
            .On("GET column-templates/11/", Template(11, "characteristics[sex]", "human", 7));
        Versions(Template(20, Organism, "base", 8), Template(21, Organism, "human", 7), Template(22, "characteristics[organism part]", "human", 7));
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private BrowseSource Source => new(harness.Notebook, harness.Sync, () => false, new FixedClock(DateTimeOffset.UnixEpoch));

    public void Dispose() => harness.Dispose();

    [Fact]
    public async Task TheTablesOwnSchemaIsUsedWithoutAsking()
    {
        await SaveTableAsync(11);
        Assert.Null((await SubmitAsync(Organism)).Next);
        Assert.Contains("\"template_id\":21", SentBody(), StringComparison.Ordinal);
        Assert.Equal([11, 22], await harness.ReadAsync(
            context => context.ColumnTemplateSchemas.Select(row => row.TemplateServerId).Order().ToListAsync(Cancellation)));
    }

    [Fact]
    public async Task ATableWithoutSchemasAsksWhichToUse()
    {
        await SaveTableAsync(null);
        var next = (await SubmitAsync(Organism)).Next!;
        Assert.DoesNotContain(harness.Requests, request => request.Route == Add);
        var values = next.CreateValues();
        var field = Assert.IsType<ChoiceField>(Assert.Single(next.Fields));
        Assert.Equal(["base", "human"], field.Options.Select(option => option.Label));
        Assert.NotNull(next.ProblemWith(values));
        values[field.Key] = field.Options[0].Id;
        await next.SubmitAsync(values, Cancellation);
        Assert.Contains("\"template_id\":20", SentBody(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task YourOwnTemplateIsOfferedBesideTheTablesSchema()
    {
        Versions(
            Template(20, Organism, "base", 8), Template(21, Organism, "human", 7),
            Template(30, Organism, null, null, "My organism", canEdit: true), Template(31, Organism, null, null, "Their organism"));
        await SaveTableAsync(11);
        var next = (await SubmitAsync(Organism)).Next!;
        Assert.Equal(
            ["human", "My organism (no schema)"], Assert.IsType<ChoiceField>(Assert.Single(next.Fields)).Options.Select(option => option.Label));
    }

    [Fact]
    public async Task AnotherSchemaCanBeNamed()
    {
        await SaveTableAsync(11);
        Assert.Null((await SubmitAsync(Organism, "Base")).Next);
        Assert.Contains("\"template_id\":20", SentBody(), StringComparison.Ordinal);
        var problem = await Assert.ThrowsAsync<SyncException>(() => SubmitAsync(Organism, "plants"));
        Assert.Equal($"There is no column \"{Organism}\" in the schema \"plants\".", problem.Message);
    }

    [Fact]
    public async Task ATemplateThatCannotBeSeenIsLeftOut()
    {
        harness.On("GET column-templates/11/", "{}", HttpStatusCode.NotFound);
        await SaveTableAsync(11);
        Assert.NotNull((await SubmitAsync(Organism)).Next);
        harness.On("GET column-templates/11/", Template(11, "characteristics[sex]", "human", 7));
        Assert.Null((await SubmitAsync(Organism)).Next);
        Assert.Contains("\"template_id\":21", SentBody(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARefreshWorksWhenTheSchemasCannotBeRead(bool isReachable)
    {
        harness.On("GET column-templates/11/", (_, _) =>
            isReachable ? StubHandler.Json("{}", HttpStatusCode.InternalServerError) : SyncHarness.NoConnection());
        await SaveTableAsync(null);
        await harness.Sync.Records.MetadataTableAsync(2, Cancellation);
        Assert.Equal(11, await harness.ReadAsync(
            context => context.MetadataColumns.Where(row => row.ServerId == 5).Select(row => row.TemplateServerId).SingleAsync(Cancellation)));
        Assert.Null((await SubmitAsync(Organism, "human")).Next);
        Assert.Contains("\"template_id\":21", SentBody(), StringComparison.Ordinal);
        Assert.Empty(await harness.EntriesAsync());
    }

    [Fact]
    public async Task AnAddedColumnIsNotReportedAsFailedWhenTheTableCannotBeReadAgain()
    {
        await SaveTableAsync(11);
        harness.On("GET metadata-tables/2/", "{}", HttpStatusCode.InternalServerError);
        Assert.Null((await SubmitAsync(Organism)).Next);
        Assert.Contains(6, await harness.ReadAsync(context => context.MetadataColumns.Select(row => row.ServerId).ToListAsync(Cancellation)));
        Assert.Single(harness.Requests, request => request.Route == Add);
        Assert.Empty(await harness.EntriesAsync());
    }

    [Theory]
    [InlineData("human", "\"template_id\":21")]
    [InlineData("plants", null)]
    [InlineData(null, null)]
    public async Task AColumnAddedOfflineIsLinkedWhenItIsSent(string? schema, string? expected)
    {
        await SaveTableAsync(null);
        await harness.SaveAsync(async context => await context.EnqueueAsync(
            new AddMetadataColumnPayload(2, Organism, "characteristics", SchemaName: schema), Guid.NewGuid(), Cancellation));
        await harness.Sync.ReplayOutboxAsync();
        Assert.Empty(await harness.EntriesAsync());
        if (expected is null)
        {
            Assert.DoesNotContain("template_id", SentBody(), StringComparison.Ordinal);
        }
        else
        {
            Assert.Contains(expected, SentBody(), StringComparison.Ordinal);
        }
    }

    private string SentBody() => harness.Requests.Last(request => request.Route == Add).Body;

    private void Versions(params string[] templates) => harness.On("GET column-templates/", (request, _) =>
        StubHandler.Json(request.RequestUri!.Query.Contains("schema_id=7", StringComparison.Ordinal)
            ? SyncHarness.Page(Template(11, "characteristics[sex]", "human", 7), Template(22, "characteristics[organism part]", "human", 7))
            : SyncHarness.Page(templates)));

    private Task SaveTableAsync(long? template) => harness.SaveAsync(
        new InstanceMetadata { CurrentUserId = 3 },
        new CachedMetadataTable { ServerId = 2, Name = "Slides", SampleCount = 4, CanEdit = true },
        new CachedMetadataColumn
        {
            ServerId = 5, MetadataTableServerId = 2, Name = "characteristics[sex]", Type = "characteristics", TemplateServerId = template,
        });

    private async Task<EditResult> SubmitAsync(string column, string schema = "")
    {
        var form = await new RecordEditor(Source).OpenAsync(new RecordEdit.AddMetadataColumn(2), Cancellation);
        var values = form.CreateValues();
        values["column"] = column;
        values["schema"] = schema;
        return await form.SubmitAsync(values, Cancellation);
    }

    private static string Template(long id, string column, string? schema, long? schemaId, string? name = null, bool canEdit = false) =>
        $$"""
        {"id": {{id}}, "name": "{{name ?? column}}", "column_name": "{{column}}", "column_type": "characteristics",
         "schema": {{schemaId?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "null"}}, "source_schema": {{(schema is null ? "null" : $"\"{schema}\"")}},
         "is_system_template": true, "visibility": "public", "can_edit": {{(canEdit ? "true" : "false")}}, "can_delete": false}
        """;

    private static string Column(long id, long template) =>
        $$"""
        {"id": {{id}}, "name": "column {{id}}", "type": "characteristics", "template": {{template}}, "column_position": {{id}}, "value": "",
         "not_applicable": false, "not_available": false, "mandatory": false, "hidden": false, "readonly": false, "staff_only": false, "modifiers": []}
        """;

    private static string Table(params string[] columns) =>
        $$"""{"id": 2, "name": "Slides", "sample_count": 4, "version": "1.0", "is_published": false, "can_edit": true, "columns": [{{string.Join(", ", columns)}}]}""";
}

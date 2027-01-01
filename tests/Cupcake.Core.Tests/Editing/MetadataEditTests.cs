using System.Net;
using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Cupcake.Core.Networking;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Cupcake.Core.Tests.Browsing;
using Cupcake.Core.Tests.Sync;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Cupcake.Core.Tests.Editing;

public sealed class MetadataEditTests : IDisposable
{
    private const long Me = 3;
    private static readonly RecordLink Link = new RecordLink.MetadataTable(2);
    private readonly SyncHarness harness = new();
    private readonly CachedMetadataTable table = new() { ServerId = 2, Name = "Slides", SampleCount = 4, CanEdit = true };

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private BrowseSource Source => new(harness.Notebook, harness.Sync, () => false, new FixedClock(DateTimeOffset.UnixEpoch));

    private BrowseSource Offline => new(harness.Notebook, null, () => true, new FixedClock(DateTimeOffset.UnixEpoch));

    public void Dispose() => harness.Dispose();

    [Fact]
    public async Task ThePageShowsWhatEachColumnHoldsAndNeeds()
    {
        var organism = Column(5, "characteristics[organism]", "human");
        organism.Modifiers = [new("2-3", "mouse")];
        var sex = Column(6, "characteristics[sex]", "unknown");
        sex.ValidatorsJson = """[{"type": "values", "params": {"values": ["male", "female"]}}]""";
        var label = Column(7, "comment[label]", "");
        label.Mandatory = true;
        await SaveAsync(table, organism, sex, label);
        var page = await PageAsync(Source);
        Assert.Equal(["Add Column", "Sample Pools (0)", "Edit Table", "Export", "Import SDRF", "Validate SDRF", "Override Columns from File", "Reorder by Schema", "Share", "Async Tasks", "Remove Samples"], page.Edits.Select(option => option.Label));
        page = (await RecordPage.For(Source, Link).LoadAsync(new DetailChoices { ["layout"] = 1 }, Cancellation))!;
        Assert.Equal(["Edit Table", "Export", "Import SDRF", "Validate SDRF", "Override Columns from File", "Reorder by Schema", "Share", "Async Tasks", "Remove Samples"], page.Edits.Select(option => option.Label));
        Assert.Equal("Add Column", Assert.Single(page.Sections[1].Edits).Label);
        var entries = Entries(page);
        Assert.Equal("human · samples 1, 4\nmouse · samples 2 to 3", entries[0].Text);
        Assert.Equal("unknown · all samples · Must be one of: male, female", entries[1].Text);
        Assert.Equal(["", "Check value", "Required"], entries.Select(entry => string.Join(", ", entry.Badges.Select(badge => badge.Text))));
        Assert.All(entries, entry => Assert.Equal(["Edit Value", "Edit Samples", "Autofill", "Find & Replace", "Column Settings", "Remove Column"], entry.Edits.Select(option => option.Label)));

        var attention = await RecordPage.For(Source, Link).LoadAsync(new DetailChoices { ["needsAttention"] = 1 }, Cancellation);
        Assert.Equal(["characteristics[sex]", "comment[label]"], Entries(attention!).Select(entry => entry.Title));
        Assert.All(Entries(await PageAsync(Offline)), entry => Assert.Equal(["Edit Value", "Edit Samples", "Autofill"], entry.Edits.Select(option => option.Label)));
    }

    [Theory]
    [InlineData(false, false, false, false, false)]
    [InlineData(true, true, false, false, false)]
    [InlineData(true, false, true, false, false)]
    [InlineData(true, false, false, true, false)]
    [InlineData(true, false, false, false, true)]
    public async Task ValuesAreOnlyEditedWhereTheMacAllowsIt(bool canEdit, bool isLocked, bool isReadOnly, bool isStaffOnly, bool isAllowed)
    {
        (table.CanEdit, table.IsLocked) = (canEdit, isLocked);
        var column = Column(5, "characteristics[organism]", "human");
        (column.Readonly, column.StaffOnly) = (isReadOnly, isStaffOnly);
        var job = new CachedInstrumentJob { ServerId = 4, JobName = "Pilot", Status = "draft", OwnerServerId = Me, MetadataTableServerId = 2 };
        await SaveAsync(table, column, job);
        Assert.Equal(isAllowed, Entries(await PageAsync(Source))[0].Edits.Any(option => option.Label == "Edit Value"));
        var opening = new RecordEditor(Source).OpenAsync(new RecordEdit.EditColumnValue(5), Cancellation);
        if (isAllowed)
        {
            await opening;
        }
        else
        {
            await Assert.ThrowsAsync<SyncException>(() => opening);
        }
    }

    [Fact]
    public async Task AWholeColumnValueWaitsInTheQueueAndKeepsTheSamplesThatDiffer()
    {
        var column = Column(5, "characteristics[organism]", "human");
        column.UpdatedAt = "t1";
        column.Modifiers = [new("2", "mouse")];
        await SaveAsync(table, column);
        var form = await OpenAsync(new RecordEdit.EditColumnValue(5));
        Assert.Equal("Applies to samples 1, 3 to 4. The other samples keep their own values.", form.Message);
        await RunAsync(new RecordEdit.EditColumnValue(5), ("value", "human"));
        Assert.Empty(await harness.EntriesAsync());
        await RunAsync(new RecordEdit.EditColumnValue(5), ("value", " rat "));
        await RunAsync(new RecordEdit.EditColumnValue(5), ("value", "yeast"));
        var payload = OutboxPayload.Read<UpdateMetadataColumnValuePayload>(Assert.Single(await harness.EntriesAsync()));
        Assert.Equal((5L, "yeast", ColumnValueUpdateTypeName, "t1"), (payload.ColumnServerId, payload.Value, payload.ValueType.ToString(), payload.ExpectedUpdatedAt));
        Assert.Null(payload.SampleIndices);
        var entry = Entries(await PageAsync(Source))[0];
        Assert.Equal("yeast · samples 1, 3 to 4\nmouse · sample 2", entry.Text);
        Assert.Contains(entry.Badges, badge => badge.Text == "Pending sync");
        Assert.Empty(harness.Requests);
    }

    [Fact]
    public async Task ChosenSamplesLeaveTheOthersInTheirRangeAlone()
    {
        var column = Column(5, "characteristics[organism]", "human");
        column.Modifiers = [new("1-4", "mouse")];
        await SaveAsync(table, column);
        await RunAsync(new RecordEdit.EditSampleValues(5), ("samples", "3"), ("value", "rat"));
        Assert.Equal("mouse · samples 1 to 2, 4\nrat · sample 3", Entries(await PageAsync(Source))[0].Text);
        var single = OutboxPayload.Read<UpdateMetadataColumnValuePayload>(Assert.Single(await harness.EntriesAsync()));
        Assert.Equal((3, "rat", "SampleSpecific"), (Assert.Single(single.SampleIndices!), single.Value, single.ValueType.ToString()));
        await RunAsync(new RecordEdit.EditSampleValues(5), ("samples", "4, 1"), ("value", "rat"));
        Assert.Equal("mouse · sample 2\nrat · samples 1, 3 to 4", string.Join('\n', Entries(await PageAsync(Source))[0].Text.Split('\n').Order()));
        var bulk = OutboxPayload.Read<BulkUpdateMetadataColumnValuesPayload>(Assert.Single(await harness.EntriesAsync()));
        Assert.Equal([1, 3, 4], bulk.Updates.Select(update => update.SampleIndex));
        var form = await OpenAsync(new RecordEdit.EditSampleValues(5));
        var values = form.CreateValues();
        values["samples"] = "7";
        Assert.Equal("Enter sample numbers from 1 to 4.", form.ProblemWith(values));
    }

    [Fact]
    public async Task AgesAndModificationsAreEditedInParts()
    {
        await SaveAsync(
            table, Column(5, "characteristics[age]", "30Y6M0D"), Column(6, "comment[modification parameters]", "NT=Oxidation;AC=UNIMOD:35"),
            Column(7, "characteristics[age]", "adult"));
        await RunAsync(new RecordEdit.EditColumnValue(5), ("years", 31.0), ("days", null));
        Assert.Equal("31Y6M0D", await ValueOfAsync(5));
        await RunAsync(new RecordEdit.EditColumnValue(6), ("MT", "Variable"));
        Assert.Equal("NT=Oxidation;AC=UNIMOD:35;MT=Variable", await ValueOfAsync(6));
        Assert.Equal("value", Assert.Single((await OpenAsync(new RecordEdit.EditColumnValue(7))).Fields, field => field is not FavouritesField).Key);
        var values = (await OpenAsync(new RecordEdit.EditColumnValue(5))).CreateValues();
        values["years"] = 1.5;
        Assert.Equal("Enter the age in whole numbers.", (await OpenAsync(new RecordEdit.EditColumnValue(5))).ProblemWith(values));
    }

    [Fact]
    public async Task ATableIsSharedWithALinkThatCanBeRevoked()
    {
        await SaveAsync(table);
        harness.On("GET metadata-tables/2/", TableJson(4))
            .On("POST metadata-tables/2/generate_share_token/", """{"share_token": "5b1c"}""")
            .On("DELETE metadata-tables/2/revoke_share_token/", (_, _) => new HttpResponseMessage(HttpStatusCode.NoContent));
        var field = Assert.IsType<TableLinkField>(Assert.Single((await OpenAsync(new RecordEdit.ShareTable(2))).Fields));
        Assert.Null(field.Link);
        Assert.Equal("https://lab.example.org/#/shared/5b1c", await field.Generate(Cancellation));

        harness.On("GET metadata-tables/2/", TableJson(4).TrimEnd().TrimEnd('}') + ", \"share_token\": \"77aa\"}");
        field = Assert.IsType<TableLinkField>(Assert.Single((await OpenAsync(new RecordEdit.ShareTable(2))).Fields));
        Assert.Equal("https://lab.example.org/#/shared/77aa", field.Link);
        await field.Revoke(Cancellation);
        Assert.Equal("DELETE metadata-tables/2/revoke_share_token/", harness.Requests[^1].Route);

        harness.On("GET metadata-tables/2/", (_, _) => SyncHarness.NoConnection())
            .On("POST metadata-tables/2/generate_share_token/", """{"detail": "Only the table owner may generate a share token."}""", HttpStatusCode.Forbidden);
        await Assert.ThrowsAsync<ApiTransportException>(() => OpenAsync(new RecordEdit.ShareTable(2)));
        Assert.Equal(
            "Only the table owner may generate a share token.",
            (await Assert.ThrowsAnyAsync<ApiException>(() => field.Generate(Cancellation))).UserFacingMessage);
    }

    [Fact]
    public async Task TermsAreSuggestedByTheServer()
    {
        var column = Column(5, "characteristics[organism]", "");
        await SaveAsync(table, column, Column(6, "comment[modification parameters]", ""));
        var asked = new List<string>();
        harness.On("GET ontology/search/suggest/", (request, _) =>
        {
            asked.Add(request.RequestUri!.Query);
            var isModification = request.RequestUri!.Query.Contains("unimod", StringComparison.Ordinal);
            return StubHandler.Json(isModification
                ? """
                  {"suggestions": [{"id": "35", "value": "Oxidation", "display_name": "Oxidation", "ontology_type": "unimod", "full_data": {
                   "accession": "UNIMOD:35", "name": "Oxidation", "delta_mono_mass": "15.994915", "delta_composition": "O",
                   "specifications": {"1": {"site": "M", "position": "Anywhere", "classification": "Artefact", "hidden": "0"},
                    "2": {"site": "K", "position": "Anywhere", "classification": "Other", "hidden": "1"}}}}]}
                  """
                : """{"suggestions": [{"id": "9606", "value": "Homo sapiens", "display_name": "Homo sapiens", "ontology_type": "species"}]}""");
        });
        var organism = Assert.IsType<TextField>((await OpenAsync(new RecordEdit.EditColumnValue(5))).Fields[0]);
        Assert.Empty(await organism.Search!("h", Cancellation));
        Assert.Equal("Homo sapiens", Assert.Single(await organism.Search!("homo", Cancellation)).Value);
        Assert.Contains("match=contains", asked[^1], StringComparison.Ordinal);
        Assert.Single(await organism.StartSearch!("homo", Cancellation));
        Assert.Contains("match=startswith", asked[^1], StringComparison.Ordinal);
        var modification = Assert.IsType<TextField>((await OpenAsync(new RecordEdit.EditColumnValue(6))).Fields[0]);
        var options = await modification.Search!("oxid", Cancellation);
        Assert.Equal(2, options.Count);
        Assert.Equal(
            ["AC=UNIMOD:35", "CF=O", "MM=15.994915", "TA=M", "PP=Anywhere", "MT=Variable"],
            options[1].Fills.Select(fill => $"{fill.Id}={fill.Label}"));
    }

    [Fact]
    public async Task FewerSamplesAreOnlyRemovedOnceTheUserConfirms()
    {
        await SaveAsync(table);
        harness.On("GET metadata-tables/2/", TableJson(4)).On("PATCH metadata-tables/2/", (_, body) =>
            body.Contains("sample_count_confirmed", StringComparison.Ordinal)
                ? StubHandler.Json(TableJson(2))
                : StubHandler.Json("""{"sample_count": ["x"], "sample_count_confirmation_details": {}}""", HttpStatusCode.BadRequest));
        var form = await OpenAsync(new RecordEdit.EditMetadataTable(2));
        var values = form.CreateValues();
        values["samples"] = 2.0;
        var needed = await Assert.ThrowsAsync<ConfirmationNeededException>(() => form.SubmitAsync(values, Cancellation));
        Assert.Equal("Reduce Anyway", needed.Label);
        values.ConfirmedTopic = needed.Topic;
        values["samples"] = 1.0;
        await Assert.ThrowsAsync<ConfirmationNeededException>(() => form.SubmitAsync(values, Cancellation));
        values["samples"] = 2.0;
        await form.SubmitAsync(values, Cancellation);
        Assert.Equal(
            """{"name":"Slides","description":"","sample_count":2,"sample_count_confirmed":true,"lab_group":null,"is_published":false,"is_locked":false}""",
            harness.Requests.Last(request => request.Route == "PATCH metadata-tables/2/").Body);
    }

    [Fact]
    public async Task AColumnAddedWhileTheConnectionDropsIsSentLater()
    {
        await SaveAsync(table);
        harness.On("GET column-templates/", SyncHarness.Page(
                """
                {"id": 1, "name": "Sex", "column_name": "characteristics[sex]", "column_type": "characteristics", "is_system_template": true,
                 "visibility": "public", "can_edit": false, "can_delete": false}
                """))
            .On("POST metadata-tables/2/add_column_with_auto_reorder/", (_, _) => SyncHarness.NoConnection());
        await RunAsync(new RecordEdit.AddMetadataColumn(2), ("column", "characteristics[sex]"));
        await RunAsync(new RecordEdit.AddMetadataColumn(2), ("column", "characteristics[sex]"));
        Assert.Equal([-2L, -1L], await harness.ReadAsync(
            context => context.MetadataColumns.Select(row => row.ServerId).OrderBy(id => id).ToListAsync(Cancellation)));
        Assert.All(await harness.EntriesAsync(), entry => Assert.Equal(OutboxOperationType.AddMetadataColumn, entry.OperationType));
        Assert.All(Entries(await PageAsync(Source)), entry => Assert.Equal(["Edit Value", "Edit Samples", "Autofill"], entry.Edits.Select(option => option.Label)));
        var problem = await Assert.ThrowsAsync<SyncException>(() => RunAsync(new RecordEdit.AddMetadataColumn(2), ("column", "nonsense")));
        Assert.Contains("Choose a column from the list", problem.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RemovingAColumnDropsItsWaitingEdits()
    {
        await SaveAsync(table, Column(5, "characteristics[organism]", "human"), Column(6, "characteristics[sex]", ""));
        await RunAsync(new RecordEdit.EditColumnValue(5), ("value", "rat"));
        await RunAsync(new RecordEdit.EditColumnValue(6), ("value", "male"));
        harness.On("POST metadata-tables/2/remove_column/", """{"message": "ok"}""").On("GET metadata-tables/2/", TableJson(4));
        await RunAsync(new RecordEdit.RemoveMetadataColumn(5));
        Assert.Equal(6, OutboxPayload.Read<UpdateMetadataColumnValuePayload>(Assert.Single(await harness.EntriesAsync())).ColumnServerId);
        Assert.Null(await harness.ReadAsync(context => context.MetadataColumns.FirstOrDefaultAsync(row => row.ServerId == 5, Cancellation)));
    }

    [Theory]
    [InlineData("9", "Enter sample numbers from 1 to 4.")]
    [InlineData("1-4", "A table needs at least one sample.")]
    [InlineData("3, 1-2, 2", null)]
    public async Task SamplesToRemoveAreCheckedFirst(string samples, string? expected)
    {
        await SaveAsync(table);
        harness.On("POST metadata-tables/2/remove_samples/", """{"old_sample_count": 4, "new_sample_count": 1, "removed": [1, 2, 3]}""");
        harness.On("GET metadata-tables/2/", TableJson(1));
        var form = await OpenAsync(new RecordEdit.RemoveSamples(2));
        var values = form.CreateValues();
        values["samples"] = samples;
        Assert.Equal(expected, form.ProblemWith(values));
        if (expected is null)
        {
            await form.SubmitAsync(values, Cancellation);
            Assert.Equal("""{"sample_indices":[1,2,3]}""", harness.Requests[^2].Body);
        }
    }

    private const string ColumnValueUpdateTypeName = "Default";

    private static IReadOnlyList<EntryItem> Entries(DetailPage page) => [.. page.Sections[1].Items.Cast<EntryItem>()];

    private static string TableJson(int samples) =>
        $$"""{"id": 2, "name": "Slides", "sample_count": {{samples}}, "version": "1.0", "is_published": false, "can_edit": true, "columns": []}""";

    private static CachedMetadataColumn Column(long id, string name, string value) => new()
    {
        ServerId = id, MetadataTableServerId = 2, Name = name, Type = name.Split('[')[0], Value = value, ColumnPosition = (int)id,
    };

    private static async Task<DetailPage> PageAsync(BrowseSource source) => (await RecordPage.For(source, Link).LoadAsync([], Cancellation))!;

    private Task<string?> ValueOfAsync(long id) =>
        harness.ReadAsync(context => context.MetadataColumns.Where(row => row.ServerId == id).Select(row => row.Value).SingleAsync(Cancellation));

    [Fact]
    public async Task AJobsTableOffersValuesUsedInItsProject()
    {
        var job = new CachedInstrumentJob { ServerId = 4, JobName = "Pilot", Status = "draft", OwnerServerId = Me, MetadataTableServerId = 2 };
        await SaveAsync(table, Column(5, "characteristics[organism]", "human"), Column(6, "comment[modification parameters]", ""), job);
        var query = "";
        harness.On("GET instrument-jobs/project_column_values/", (request, _) =>
        {
            query = Uri.UnescapeDataString(request.RequestUri!.Query);
            return StubHandler.Json("""{"values": ["mouse", "rat", "yeast"], "session_annotation_values": ["rat"]}""", HttpStatusCode.OK);
        });
        var field = Assert.Single((await OpenAsync(new RecordEdit.EditColumnValue(5))).Fields.OfType<ProjectValuesField>());
        var values = await field.Load(Cancellation);
        Assert.Equal("?job_id=4&column_name=characteristics[organism]", query);
        Assert.Equal(["rat"], values.SessionNotes);
        Assert.Equal(["mouse", "yeast"], values.History);
        Assert.Equal([new FormOption("value", "yeast")], field.Fill("yeast"));
        Assert.Empty(Assert.Single((await OpenAsync(new RecordEdit.EditSampleValues(6, 1))).Fields.OfType<ProjectValuesField>()).Fill("Oxidation"));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(4L, true)]
    public async Task ProjectValuesNeedASentJobAndTheServer(long? jobId, bool worksOffline)
    {
        var job = new CachedInstrumentJob { ServerId = jobId, JobName = "Pilot", Status = "draft", OwnerServerId = Me, MetadataTableServerId = 2 };
        await SaveAsync(table, Column(5, "characteristics[organism]", "human"), job);
        var source = new BrowseSource(harness.Notebook, harness.Sync, () => worksOffline, new FixedClock(DateTimeOffset.UnixEpoch));
        var form = await new RecordEditor(source).OpenAsync(new RecordEdit.EditColumnValue(5), Cancellation);
        Assert.Empty(form.Fields.OfType<ProjectValuesField>());
    }

    private Task<EditForm> OpenAsync(RecordEdit edit) => new RecordEditor(Source).OpenAsync(edit, Cancellation);

    private async Task RunAsync(RecordEdit edit, params (string Key, object? Value)[] entries)
    {
        var form = await OpenAsync(edit);
        var values = form.CreateValues();
        foreach (var (key, value) in entries)
        {
            values[key] = value;
        }

        await form.SubmitAsync(values, Cancellation);
    }

    private Task SaveAsync(params object[] rows) => harness.SaveAsync([new InstanceMetadata { CurrentUserId = Me }, .. rows]);
}

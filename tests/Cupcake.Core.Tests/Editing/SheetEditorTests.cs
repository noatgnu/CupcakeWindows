using System.Net;
using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Cupcake.Core.Metadata.Sheets;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Storage;
using Cupcake.Core.Sync;
using Cupcake.Core.Tests.Browsing;
using Cupcake.Core.Tests.Sync;
using Xunit;

namespace Cupcake.Core.Tests.Editing;

public sealed class SheetEditorTests : IDisposable
{
    private const string Send = "POST metadata-columns/5/bulk_update_sample_values/";
    private static readonly RecordLink Link = new RecordLink.MetadataTable(2);
    private readonly SyncHarness harness = new();
    private readonly CachedMetadataTable table = new() { ServerId = 2, Name = "Slides", SampleCount = 3, CanEdit = true };
    private readonly CachedMetadataColumn organism = Column(5, "characteristics[organism]", "human");
    private bool worksOffline;

    public SheetEditorTests()
    {
        organism.UpdatedAt = "2026-01-01T00:00:00Z";
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private BrowseSource Source => new(harness.Notebook, harness.Sync, () => worksOffline, new FixedClock(DateTimeOffset.UnixEpoch));

    public void Dispose() => harness.Dispose();

    [Fact]
    public async Task EditsAreSentAtOnceAndCanBeUndone()
    {
        await SaveAsync(table, organism);
        harness.On(Send, (_, body) => StubHandler.Json(body.Contains("mouse", StringComparison.Ordinal)
            ? Reply("""[{"samples": "2-3", "value": "mouse"}]""", "2026-01-02T00:00:00Z")
            : Reply("[]", "2026-01-03T00:00:00Z")));
        var editor = new SheetEditor(Source);
        var outcome = await editor.ApplyAsync(Paste(await SheetAsync(), "mouse\nmouse", 2), Cancellation);
        Assert.Equal(new SheetOutcome("Paste: 2 cells updated", "", true), outcome);
        Assert.Equal(["human", "mouse", "mouse"], await ValuesAsync());
        Assert.Equal(("Paste", null), (editor.UndoLabel, editor.RedoLabel));
        Assert.Equal("Undo Paste: 2 cells updated", (await editor.UndoAsync(Cancellation)).Status);
        Assert.Equal(["human", "human", "human"], await ValuesAsync());
        Assert.Equal(
            """{"updates":[{"sample_index":2,"value":"human"},{"sample_index":3,"value":"human"}],"expected_updated_at":"2026-01-02T00:00:00Z"}""",
            harness.Requests[^1].Body);
        Assert.Equal((null, "Paste"), (editor.UndoLabel, editor.RedoLabel));
        Assert.Equal("Redo Paste: 2 cells updated", (await editor.RedoAsync(Cancellation)).Status);
        Assert.Empty(await harness.EntriesAsync());
    }

    [Fact]
    public async Task EditsWaitWhenThereIsNoConnection()
    {
        await SaveAsync(table, organism);
        harness.On(Send, (_, _) => SyncHarness.NoConnection());
        var editor = new SheetEditor(Source);
        Assert.Equal("Paste: 1 cell waiting to sync", (await editor.ApplyAsync(Paste(await SheetAsync(), "mouse", 2), Cancellation)).Status);
        var sheet = await SheetAsync();
        Assert.Equal([CellState.Filled, CellState.Waiting, CellState.Filled], sheet.Columns[0].Cells.Select(cell => cell.State));
        await editor.ApplyAsync(Paste(sheet, "rat", 3), Cancellation);
        Assert.Single(harness.Requests);
        worksOffline = true;
        await editor.UndoAsync(Cancellation);
        var payload = OutboxPayload.Read<BulkUpdateMetadataColumnValuesPayload>(Assert.Single(await harness.EntriesAsync()));
        Assert.Equal([new SampleValue(2, "mouse"), new SampleValue(3, "human")], payload.Updates);
        Assert.Equal("2026-01-01T00:00:00Z", payload.ExpectedUpdatedAt);
    }

    [Fact]
    public async Task AChangeOnTheServerIsShownInsteadOfOverwritten()
    {
        await SaveAsync(table, organism);
        harness.On(Send, (_, _) => StubHandler.Json("{}", HttpStatusCode.Conflict)).On(
            "GET metadata-tables/2/",
            $$"""
              {"id": 2, "name": "Slides", "sample_count": 3, "version": "1.0", "is_published": false, "can_edit": true,
               "columns": [{{ColumnJson("yeast", "[]", "2026-02-01T00:00:00Z")}}]}
              """);
        var editor = new SheetEditor(Source);
        var outcome = await editor.ApplyAsync(Paste(await SheetAsync(), "mouse", 2), Cancellation);
        Assert.Equal("The column characteristics[organism] changed on the server. The latest values are now shown.", outcome.Problem);
        Assert.False(outcome.HasChanges);
        Assert.Null(editor.UndoLabel);
        Assert.Equal(["yeast", "yeast", "yeast"], await ValuesAsync());
        Assert.Empty(await harness.EntriesAsync());
    }

    [Fact]
    public async Task AnUndoThatFailsCanBeTriedAgain()
    {
        await SaveAsync(table, organism);
        worksOffline = true;
        var editor = new SheetEditor(Source);
        await editor.ApplyAsync(SheetEdit.Clear(await SheetAsync(), (await SheetAsync()).Everything), Cancellation);
        await harness.SaveAsync(async context => (await context.MetadataTables.FindAsync([2L], Cancellation))!.IsLocked = true);
        Assert.Equal("You can't edit this column.", (await editor.UndoAsync(Cancellation)).Problem);
        Assert.Equal(("Clear Range", null), (editor.UndoLabel, editor.RedoLabel));
        await harness.SaveAsync(async context => (await context.MetadataTables.FindAsync([2L], Cancellation))!.IsLocked = false);
        await editor.UndoAsync(Cancellation);
        Assert.Equal(["human", "human", "human"], await ValuesAsync());
        Assert.Null(editor.UndoLabel);
    }

    [Fact]
    public async Task AnUndoThatPartlyFailsKeepsTheRestForAnotherTry()
    {
        var disease = Column(6, "characteristics[disease]", "normal");
        await SaveAsync(table, organism, disease);
        worksOffline = true;
        var editor = new SheetEditor(Source);
        await editor.ApplyAsync(Paste(await SheetAsync(), "mouse\tcancer", 2), Cancellation);
        await SetReadonlyAsync(true);
        var outcome = await editor.UndoAsync(Cancellation);
        Assert.Equal(("Undo Paste: 1 cell updated", "You can't edit this column."), (Local(outcome.Status), outcome.Problem));
        Assert.Equal(("human", "cancer"), await SecondSampleAsync());
        Assert.Equal(("Paste", "Paste"), (editor.UndoLabel, editor.RedoLabel));
        await SetReadonlyAsync(false);
        await editor.UndoAsync(Cancellation);
        Assert.Equal(("human", "normal"), await SecondSampleAsync());
        Assert.Null(editor.UndoLabel);
        await SetReadonlyAsync(true);
        await editor.RedoAsync(Cancellation);
        Assert.Equal(("human", "normal"), await SecondSampleAsync());
        await SetReadonlyAsync(false);
        await editor.RedoAsync(Cancellation);
        await editor.RedoAsync(Cancellation);
        Assert.Equal(("mouse", "cancer"), await SecondSampleAsync());
        Assert.Null(editor.RedoLabel);

        static string Local(string status) => status.Replace("waiting to sync", "updated", StringComparison.Ordinal);

        Task SetReadonlyAsync(bool isReadonly) =>
            harness.SaveAsync(async context => (await context.MetadataColumns.FindAsync([6L], Cancellation))!.Readonly = isReadonly);

        async Task<(string, string)> SecondSampleAsync()
        {
            var columns = (await SheetAsync()).Columns;
            return (columns[0].ValueAt(2), columns[1].ValueAt(2));
        }
    }

    [Fact]
    public async Task UndoAndRedoLeaveNewerValuesAlone()
    {
        await SaveAsync(table, organism);
        worksOffline = true;
        var editor = new SheetEditor(Source);
        await editor.ApplyAsync(Paste(await SheetAsync(), "mouse\nmouse", 2), Cancellation);
        await SetAsync("mouse", "yeast");
        var outcome = await editor.UndoAsync(Cancellation);
        Assert.Equal(("1 cell was left alone because it has changed since.", true), (outcome.Problem, outcome.HasChanges));
        Assert.Equal(["human", "human", "yeast"], await ValuesAsync());
        Assert.Null(editor.UndoLabel);
        await SetAsync("rat", "yeast");
        outcome = await editor.RedoAsync(Cancellation);
        Assert.Equal(("1 cell was left alone because it has changed since.", false), (outcome.Problem, outcome.HasChanges));
        Assert.Equal(["human", "rat", "yeast"], await ValuesAsync());
        Assert.Equal((null, null), (editor.UndoLabel, editor.RedoLabel));

        Task SetAsync(string second, string third) => harness.SaveAsync(async context =>
            (await context.MetadataColumns.FindAsync([5L], Cancellation))!.Modifiers = [new("2", second), new("3", third)]);
    }

    [Theory]
    [InlineData(4L, true, false, true)]
    [InlineData(4L, false, true, false)]
    [InlineData(null, false, true, true)]
    [InlineData(null, true, false, false)]
    public async Task TheServerDecidesWhoFillsInStaffColumnsOfItsJobs(long? jobId, bool serverAllows, bool isAssigned, bool canEdit)
    {
        organism.StaffOnly = true;
        await SaveAsync(table, organism, new CachedInstrumentJob
        {
            ServerId = jobId, JobName = "Pilot", Status = "submitted", OwnerServerId = 9, MetadataTableServerId = 2,
            CanEditStaffOnlyColumns = serverAllows, StaffServerIds = isAssigned ? [3] : [],
        });
        Assert.Equal(canEdit, Assert.Single((await SheetAsync()).Columns).CanEdit);
    }

    [Fact]
    public async Task TheGridShowsWhatEachCellNeeds()
    {
        var name = Column(6, "source name", "");
        (name.Mandatory, name.Modifiers) = (true, [new("1", " liver "), new("3", "not available")]);
        var sex = Column(7, "characteristics[sex]", "unknown");
        (sex.ValidatorsJson, sex.Modifiers) = ("""[{"type": "values", "params": {"values": ["male", "female"]}}]""", [new("2", ""), new("3", "male")]);
        var operatorName = Column(8, "comment[operator]", "kim");
        operatorName.Readonly = true;
        await SaveAsync(table, organism, name, sex, operatorName);
        var sheet = await SheetAsync();
        Assert.Equal(["1 · liver", "Sample 2", "3 · not available"], sheet.Samples);
        Assert.Equal([CellState.Filled, CellState.Required, CellState.NotApplicable], sheet.Columns[1].Cells.Select(cell => cell.State));
        Assert.Equal([CellState.Invalid, CellState.Empty, CellState.Filled], sheet.Columns[2].Cells.Select(cell => cell.State));
        Assert.Equal("Must be one of: male, female", sheet.Columns[2].Cells[0].Problem);
        Assert.All(sheet.Columns[3].Cells, cell => Assert.Equal(CellState.Locked, cell.State));
    }

    [Fact]
    public async Task ColumnsAreFoundByNameAndByWhoFillsThemIn()
    {
        var staff = Column(6, "comment[instrument]", "");
        staff.StaffOnly = true;
        await SaveAsync(table, organism, staff);
        Assert.Equal([6L], await IdsAsync(new DetailChoices { ["show"] = 2 }));
        Assert.Equal([5L], await IdsAsync(new DetailChoices { ["show"] = 1 }));
        Assert.Equal([5L], await IdsAsync(new DetailChoices { Search = " ORGANISM " }));

        async Task<IEnumerable<long>> IdsAsync(DetailChoices choices) =>
            (await RecordPage.For(Source, Link).LoadAsync(choices, Cancellation))!.Sheet!.Columns.Select(column => column.Id);
    }

    [Fact]
    public async Task TheChosenLayoutIsRemembered()
    {
        await SaveAsync(table, organism);
        var file = Path.Combine(harness.Notebook.Paths.Directory, "preferences.json");
        var first = new BrowseSource(harness.Notebook, null, () => true, TimeProvider.System, new ViewPreferences(file));
        var page = RecordPage.For(first, Link);
        Assert.True((await page.LoadAsync([], Cancellation))!.ShowsGrid);
        page.Remember(new DetailChoices { ["layout"] = 1 });
        var later = new BrowseSource(harness.Notebook, null, () => true, TimeProvider.System, new ViewPreferences(file));
        Assert.False((await RecordPage.For(later, Link).LoadAsync([], Cancellation))!.ShowsGrid);
        await File.WriteAllTextAsync(file, "nonsense", Cancellation);
        Assert.False(new ViewPreferences(file).GroupsMetadataByColumn);
    }

    [Fact]
    public async Task OneCellIsEditedWithItsOwnValueAndCanBeUndone()
    {
        organism.Modifiers = [new("2", "mouse")];
        await SaveAsync(table, organism);
        worksOffline = true;
        var form = await new RecordEditor(Source).OpenAsync(new RecordEdit.EditSampleValues(5, 2), Cancellation);
        Assert.Equal(("Only sample 2 gets this value.", "mouse"), (form.Message, Assert.IsType<TextField>(Assert.Single(form.Fields, field => field is not FavouritesField)).Value));
        var values = form.CreateValues();
        values["value"] = "rat";
        var result = await form.SubmitAsync(values, Cancellation);
        var editor = new SheetEditor(Source);
        editor.Record(result.Changed!);
        Assert.Equal("Edit characteristics[organism]", editor.UndoLabel);
        await editor.UndoAsync(Cancellation);
        Assert.Equal(["human", "mouse", "human"], await ValuesAsync());

        form = await new RecordEditor(Source).OpenAsync(new RecordEdit.EditColumnValue(5), Cancellation);
        values = form.CreateValues();
        values["value"] = "yeast";
        Assert.Equal([1, 3], (await form.SubmitAsync(values, Cancellation)).Changed!.Columns[0].Samples.Select(change => change.Sample));
    }

    [Fact]
    public async Task FormsShowWhatWillChange()
    {
        await SaveAsync(table, organism);
        var sheet = await SheetAsync();
        var editor = new RecordEditor(Source);
        var fill = await editor.OpenAsync(new RecordEdit.FillCells(sheet, sheet.Everything), Cancellation);
        var values = fill.CreateValues();
        Assert.Equal("human 1, human 2, human 3, human 4", fill.Preview!(values).Summary);
        values["width"] = 2.0;
        Assert.Equal("human 01", (await fill.SubmitAsync(values, Cancellation)).ToApply!.Columns[0].Samples[0].After);
        values["step"] = null;
        Assert.Equal("Start and step have to be whole numbers.", fill.ProblemWith(values));

        var paste = await editor.OpenAsync(new RecordEdit.PasteCells(sheet, new SheetPosition(0, 3), "rat\nyeast"), Cancellation);
        var preview = paste.Preview!(paste.CreateValues());
        Assert.Equal("1 cell will change\nLeaves out 1 row and 0 columns past the end of the table", preview.Summary);
        Assert.Equal(new PreviewLine("characteristics[organism] · Sample 3", "human → rat", "", BadgeTone.Neutral), Assert.Single(preview.Lines));
        Assert.Equal(("Paste All (1)", "", true), (preview.SubmitLabel, preview.OtherLabel, preview.CanSubmit));

        var replace = await editor.OpenAsync(new RecordEdit.ReplaceInCells(sheet, 5, false), Cancellation);
        values = replace.CreateValues();
        Assert.False(replace.Preview!(values).CanSubmit);
        values["find"] = "man";
        Assert.Equal("Will replace 3 cells in 1 column", replace.Preview(values).Summary);
        Assert.Equal("hu", (await replace.SubmitAsync(values, Cancellation)).ToApply!.Columns[0].Samples[2].After);
    }

    private static SheetEdit Paste(SheetTable sheet, string text, int sample) =>
        PastedCells.Read(text, sheet, new SheetPosition(0, sample)).ToEdit(includesFlagged: true);

    private static CachedMetadataColumn Column(long id, string name, string value) => new()
    {
        ServerId = id, MetadataTableServerId = 2, Name = name, Type = "characteristics", Value = value, ColumnPosition = (int)id,
    };

    private static string ColumnJson(string value, string modifiers, string updatedAt) =>
        $$"""
          {"id": 5, "name": "characteristics[organism]", "type": "characteristics", "column_position": 5, "value": "{{value}}", "not_applicable": false,
           "not_available": false, "mandatory": false, "hidden": false, "readonly": false, "staff_only": false, "modifiers": {{modifiers}}, "updated_at": "{{updatedAt}}"}
          """;

    private static string Reply(string modifiers, string updatedAt) =>
        $$"""{"message": "ok", "updated_count": 2, "failed_count": 0, "column": {{ColumnJson("human", modifiers, updatedAt)}}}""";

    private async Task<SheetTable> SheetAsync() => (await RecordPage.For(Source, Link).LoadAsync([], Cancellation))!.Sheet!;

    private async Task<IEnumerable<string>> ValuesAsync() => (await SheetAsync()).Columns[0].Cells.Select(cell => cell.Value);

    private Task SaveAsync(params object[] rows) => harness.SaveAsync([new InstanceMetadata { CurrentUserId = 3 }, .. rows]);
}

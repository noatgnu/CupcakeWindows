using System.Net;
using System.Text;
using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Cupcake.Core.Networking.Metadata;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Storage;
using Cupcake.Core.Sync;
using Cupcake.Core.Tests.Browsing;
using Cupcake.Core.Tests.Sync;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Cupcake.Core.Tests.Editing;

public sealed class TableFileTests : IDisposable
{
    private const string Queued = """{"task_id": "t1", "message": "queued"}""";
    private static readonly RecordLink Table = new RecordLink.MetadataTable(2);
    private static readonly RecordLink Tasks = new RecordLink.ServerTasks();
    private readonly SyncHarness harness = new();
    private readonly CachedMetadataTable table = new() { ServerId = 2, Name = "Slides", SampleCount = 4, CanEdit = true };
    private readonly BrowseSource source;

    public TableFileTests()
    {
        source = new BrowseSource(
            harness.Notebook, harness.Sync, () => false, new FixedClock(DateTimeOffset.UnixEpoch),
            new ViewPreferences(Path.Combine(harness.Notebook.Paths.Directory, "preferences.json")));
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose() => harness.Dispose();

    [Fact]
    public async Task AnExportAsksForTheColumnsInTheirOrderAndRemembersTheTool()
    {
        await SaveAsync(table, Column(6, 1), Column(5, 2), new CachedSamplePool { ServerId = 9, MetadataTableServerId = 2, PoolName = "Pool A" });
        harness.On("POST async-export/sdrf_file/", Queued).On("POST async-export/excel_template/", Queued);
        var (form, values) = await OpenAsync(new RecordEdit.ExportTable(2));
        Assert.Equal(("", false), (form.Message, values.IsOn("namesTool")));
        values["namesTool"] = true;
        Assert.Equal("Export Queued", (await form.SubmitAsync(values, Cancellation)).Report!.Title);
        Assert.Matches(
            """^\{"metadata_table_id":2,"metadata_column_ids":\[6,5\],"sample_number":4,"include_pools":true,"include_annotation_tool":true,"annotation_tool":"cupcake-windows v\d+\.\d+\.\d+"\}$""",
            harness.Requests[0].Body);
        (form, values) = await OpenAsync(new RecordEdit.ExportTable(2));
        Assert.True(values.IsOn("namesTool"));
        values["format"] = "excel";
        await form.SubmitAsync(values, Cancellation);
        Assert.Contains("\"include_annotation_tool\":false", harness.Requests[1].Body, StringComparison.Ordinal);
        Assert.True(source.Preferences!.NamesCupcakeInSdrf);
        Assert.False(source.Preferences.GroupsMetadataByColumn);
    }

    [Fact]
    public async Task UnsentEditsAreMentioned()
    {
        await SaveAsync(table, Column(5, 1));
        var (edit, value) = await OpenAsync(new RecordEdit.EditColumnValue(5));
        value["value"] = "rat";
        await edit.SubmitAsync(value, Cancellation);
        Assert.Equal(
            "Some changes to this table haven't reached the server yet. They won't be in the file.",
            (await OpenAsync(new RecordEdit.ExportTable(2))).Form.Message);
    }

    [Fact]
    public async Task AnImportUpdatesTheTableWhenTheServerIsDone()
    {
        await SaveAsync(table, Column(5, 1));
        var status = "STARTED";
        harness.On("POST async-import/sdrf_file/", Queued)
            .On("GET async-tasks/", (_, _) => StubHandler.Json(SyncHarness.Page(Row("t1", "IMPORT_SDRF", status))))
            .On("GET metadata-tables/2/", """
                {"id": 2, "name": "Slides", "sample_count": 6, "version": "1.0", "is_published": false, "can_edit": true, "columns": []}
                """);
        var (form, values) = await OpenAsync(new RecordEdit.ImportTable(2));
        Assert.DoesNotContain(form.Fields, field => field.Key == "scope");
        values["file"] = await FileAsync([.. Encoding.UTF8.Preamble, .. "source name\nliver"u8]);
        values["replaces"] = true;
        await form.SubmitAsync(values, Cancellation);
        var sent = harness.Requests[0].Body;
        Assert.Contains("name=\"replace_existing\"\r\n\r\ntrue", sent, StringComparison.Ordinal);
        Assert.Contains("name=\"import_type\"\r\n\r\nuser_metadata", sent, StringComparison.Ordinal);
        Assert.Contains("\r\n\r\nsource name\nliver", sent, StringComparison.Ordinal);

        var tasks = RecordPage.For(source, Tasks);
        await tasks.RefreshAsync([], false, Cancellation);
        Assert.Equal("Cancel", Assert.Single((await tasks.LoadAsync([], Cancellation))!.Sections[0].Items[0].Edits).Label);
        var shown = (await RecordPage.For(source, Table).LoadAsync([], Cancellation))!;
        Assert.Equal("Importing", Assert.Single(shown.Badges).Text);
        Assert.Equal(4, await SamplesAsync());

        var followed = RecordPage.For(source, Table);
        Assert.True(await followed.FollowAsync(new LiveEvent.Connected(), Cancellation));
        shown = (await followed.LoadAsync([], Cancellation))!;
        Assert.Contains(shown.Edits, option => option.Label == "Async Tasks (1)");
        Assert.DoesNotContain(harness.Requests, request => request.Route == "GET metadata-tables/2/");
        var arrived = new System.Collections.Concurrent.ConcurrentQueue<LiveEvent>();
        using var subscription = harness.Sync.Live.Subscribe(LiveTopic.Notifications, arrived.Enqueue);
        var listed = harness.Requests.Count(request => request.Route == "GET async-tasks/");
        await harness.Live.SendAsync(
            "/ws/ccc/notifications/", """{"type": "async_task.update", "task_id": "t1", "task_type": "IMPORT_SDRF", "status": "SUCCESS", "progress_percentage": 100}""");
        await LiveServer.UntilAsync(() => arrived.Contains(new LiveEvent.TableChanged(2)));
        foreach (var change in arrived)
        {
            Assert.True(await followed.FollowAsync(change, Cancellation));
        }

        Assert.Equal(listed, harness.Requests.Count(request => request.Route == "GET async-tasks/"));
        shown = (await followed.LoadAsync([], Cancellation))!;
        Assert.Empty(shown.Badges);
        Assert.Contains(shown.Edits, option => option.Label == "Async Tasks");
        Assert.Equal(6, await SamplesAsync());

        Task<int> SamplesAsync() => harness.ReadAsync(context => context.MetadataTables.Select(row => row.SampleCount).SingleAsync(Cancellation));
    }

    [Fact]
    public async Task AnImportThatFinishesBeforeItsReplyStillUpdatesTheTable()
    {
        await SaveAsync(table, Column(5, 1));
        var arrived = new System.Collections.Concurrent.ConcurrentQueue<LiveEvent>();
        using var subscription = harness.Sync.Live.Subscribe(LiveTopic.Notifications, arrived.Enqueue);
        harness.On("POST async-import/sdrf_file/", (_, _) =>
            {
                harness.Live.SendAsync("/ws/ccc/notifications/", """{"type": "async_task.update", "task_id": "t1", "status": "SUCCESS"}""")
                    .GetAwaiter().GetResult();
                LiveServer.UntilAsync(() => !arrived.IsEmpty).GetAwaiter().GetResult();
                return StubHandler.Json(Queued);
            })
            .On("GET metadata-tables/2/", """
                {"id": 2, "name": "Slides", "sample_count": 6, "version": "1.0", "is_published": false, "can_edit": true, "columns": []}
                """);
        var (form, values) = await OpenAsync(new RecordEdit.ImportTable(2));
        values["file"] = await FileAsync("source name\nliver"u8.ToArray());
        await form.SubmitAsync(values, Cancellation);
        await LiveServer.UntilAsync(() => arrived.Contains(new LiveEvent.TableChanged(2)));
        Assert.Equal(6, await harness.ReadAsync(context => context.MetadataTables.Select(row => row.SampleCount).SingleAsync(Cancellation)));
    }

    [Fact]
    public async Task OnlyTextFilesAreImported()
    {
        await SaveAsync(table, Column(5, 1));
        Assert.Equal("Cupcake can't read that file.", await ProblemAsync(Path.Combine(harness.Notebook.Paths.Directory, "missing.tsv")));
        Assert.Equal("That file is empty.", await ProblemAsync(await FileAsync(" \n"u8.ToArray())));
        Assert.StartsWith("That isn't a text file", await ProblemAsync(await FileAsync([0x50, 0x4b, 0xff, 0xfe])), StringComparison.Ordinal);
        Assert.Empty(harness.Requests);

        async Task<string> ProblemAsync(string path)
        {
            var (form, values) = await OpenAsync(new RecordEdit.ImportTable(2));
            values["file"] = path;
            return (await Assert.ThrowsAsync<SyncException>(() => form.SubmitAsync(values, Cancellation))).Message;
        }
    }

    [Fact]
    public async Task StaffChooseWhichColumnsAreImported()
    {
        await harness.SaveAsync(new InstanceMetadata { CurrentUserId = 3, IsStaff = true }, table, Column(5, 1));
        harness.On("POST async-import/sdrf_file/", Queued);
        var (form, values) = await OpenAsync(new RecordEdit.ImportTable(2));
        values["file"] = await FileAsync("source name\nliver"u8.ToArray());
        values["scope"] = "both";
        await form.SubmitAsync(values, Cancellation);
        Assert.Contains("name=\"import_type\"\r\n\r\nboth", harness.Requests[0].Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TasksOfferWhatTheirStateAllows()
    {
        await SaveAsync(table, Column(5, 1));
        harness.On("POST async-export/sdrf_file/", Queued).On("GET async-tasks/", SyncHarness.Page(
            Row("t1", "EXPORT_SDRF", "FAILURE", "Disk full"), Row("t2", "EXPORT_SDRF", "FAILURE"), Row("t3", "EXPORT_EXCEL", "SUCCESS"),
            Row("t4", "VALIDATE_TABLE", "SUCCESS"), Row("t5", "IMPORT_SDRF", "SUCCESS"), Row("t6", "IMPORT_SDRF", "QUEUED")));
        var (form, values) = await OpenAsync(new RecordEdit.ExportTable(2));
        await form.SubmitAsync(values, Cancellation);
        var page = RecordPage.For(source, Tasks);
        Assert.Equal("Tasks are shown when Cupcake can reach the server.", (await page.LoadAsync([], Cancellation))!.Sections[0].EmptyMessage);
        await page.RefreshAsync([], false, Cancellation);
        var shown = (await page.LoadAsync([], Cancellation))!;
        Assert.Equal(("Async Tasks (6)", "Clear Completed"), (shown.Title, Assert.Single(shown.Edits).Label));
        Assert.Equal(
            ["Retry|Delete", "Delete", "Download|Delete", "View Report|Delete", "Delete", "Cancel"],
            shown.Sections[0].Items.Select(item => string.Join('|', item.Edits.Select(edit => edit.Label))));
        var failed = Assert.IsType<EntryItem>(shown.Sections[0].Items[0]);
        Assert.Equal(("Export SDRF", "Slides", "Just now\nDisk full"), (failed.Title, failed.Detail, failed.Text));
        Assert.EndsWith("\n40% · Reading", Assert.IsType<EntryItem>(shown.Sections[0].Items[5]).Text, StringComparison.Ordinal);
        Assert.Equal(2, (await page.LoadAsync(new DetailChoices { ["status"] = 4 }, Cancellation))!.Sections[0].Items.Count);

        harness.On("POST async-export/sdrf_file/", """{"task_id": "t7", "message": "queued"}""").On("DELETE async-tasks/t6/cancel/", "")
            .On("DELETE async-tasks/cleanup_completed/", "");
        await RunAsync(failed.Edits[0].Edit);
        Assert.Equal(harness.Requests[0].Body, harness.Requests[^1].Body);
        await RunAsync(shown.Sections[0].Items[5].Edits[0].Edit);
        await RunAsync(shown.Edits[0].Edit);
        Assert.Equal(["DELETE async-tasks/t6/cancel/", "DELETE async-tasks/cleanup_completed/"], harness.Requests.TakeLast(2).Select(request => request.Route));
        await Assert.ThrowsAsync<SyncException>(() => RunAsync(failed.Edits[0].Edit));
        await page.RefreshAsync([], false, Cancellation);
        Assert.Equal(["Delete"], (await page.LoadAsync([], Cancellation))!.Sections[0].Items[0].Edits.Select(edit => edit.Label));
    }

    [Fact]
    public async Task AFileIsDownloadedSavedAndCleanedUp()
    {
        harness.On(
                "GET async-tasks/t3/download_url/",
                """{"download_url": "https://lab.example.org/api/v1/async-tasks/t3/download/?token=x", "filename": "../Slides: A.sdrf.tsv"}""")
            .On("GET async-tasks/t3/download/", (_, _) => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("source name") });
        var file = (await RunAsync(new RecordEdit.DownloadTaskFile("t3"))).File!;
        Assert.Equal("_Slides_ A.sdrf.tsv", file.Name);
        var target = Path.Combine(harness.Notebook.Paths.Directory, "saved.tsv");
        await file.SaveToAsync(target, Cancellation);
        file.Dispose();
        Assert.Equal("source name", await File.ReadAllTextAsync(target, Cancellation));
        await Assert.ThrowsAsync<SyncException>(() => file.SaveToAsync(target, Cancellation));
    }

    [Fact]
    public async Task AValidationIsFollowedToItsReport()
    {
        await SaveAsync(table, Column(5, 1));
        var state = """{"id": "t1", "status": "STARTED", "progress_percentage": 40, "progress_description": "Reading", "metadata_table_id": 2}""";
        harness.On("GET async-validation/available_schemas/", """[{"name": "human"}, {"name": "ms-proteomics", "description": "Mass spectrometry"}]""")
            .On("POST async-validation/metadata_table/", Queued)
            .On("GET async-tasks/t1/", (_, _) => StubHandler.Json(state));
        var (form, values) = await OpenAsync(new RecordEdit.ValidateTable(2));
        var schemas = Assert.IsType<ChecklistField>(form.Fields[^1]);
        Assert.Equal(["Ms Proteomics", "Human"], schemas.Options.Select(option => option.Label));
        values["schemas"] = new RowList<string>([]);
        Assert.Equal("Schemas is needed.", form.ProblemWith(values));
        values["schemas"] = new RowList<string>(["ms-proteomics", "human"]);
        values["skipsOntology"] = true;
        var link = (await form.SubmitAsync(values, Cancellation)).Presents!;
        Assert.Equal(
            """{"metadata_table_id":2,"schema_names":["human","ms-proteomics"],"skip_ontology":true,"include_pools":true,"validate_sdrf_format":true}""",
            harness.Requests[^1].Body);

        var page = RecordPage.For(source, link);
        await page.RefreshAsync([], false, Cancellation);
        var shown = (await page.LoadAsync([], Cancellation))!;
        Assert.Equal(new ProgressItem(40, "Reading"), shown.Sections[0].Items[0]);
        Assert.Empty(shown.Edits);
        var asked = harness.Requests.Count;
        Assert.False(await page.FollowAsync(new LiveEvent.TaskChanged("other", "SUCCESS"), Cancellation));
        Assert.True(await page.FollowAsync(new LiveEvent.TaskChanged("t1", "STARTED") { Progress = 80, Description = "Checking" }, Cancellation));
        shown = (await page.LoadAsync([], Cancellation))!;
        Assert.Equal(new ProgressItem(80, "Checking"), shown.Sections[0].Items[0]);
        Assert.Equal(asked, harness.Requests.Count);

        state = """
            {"id": "t1", "status": "SUCCESS", "metadata_table_id": 2, "result": {"success": false, "metadata_table_name": "Slides",
             "summary": {"total_schemas": 2, "passed_schemas": 1, "failed_schemas": 1}, "schema_results": [
              {"schema_name": "human", "success": true, "errors": [], "warnings": []},
              {"schema_name": "ms-proteomics", "success": false, "errors": ["[Row 2, Column 'organism'] Value: \"mose\" is unknown → Suggestion: mouse"], "warnings": ["Few rows"]}]}}
            """;
        Assert.True(await page.FollowAsync(new LiveEvent.TaskChanged("t1", "SUCCESS"), Cancellation));
        shown = (await page.LoadAsync([], Cancellation))!;
        Assert.Equal(["Result", "human · Passed", "ms-proteomics · 1 error"], shown.Sections.Select(section => section.Title));
        Assert.Contains(new FieldItem("Schemas passed", "1 of 2"), shown.Sections[0].Items);
        var issue = Assert.IsType<EntryItem>(shown.Sections[2].Items[0]);
        Assert.Equal(("Row 2, organism", "Value: mose", "is unknown\nSuggestion: mouse"), (issue.Title, issue.Detail, issue.Text));
        var again = Assert.Single(shown.Edits);
        Assert.Equal("Validate Again", again.Label);
        var (_, kept) = await OpenAsync(again.Edit);
        Assert.Equal(["human", "ms-proteomics"], kept.Chosen("schemas").Order(StringComparer.Ordinal));
        Assert.True(kept.IsOn("skipsOntology"));
        var fromTasks = RecordPage.For(source, new RecordLink.ValidationReport("t1"));
        await fromTasks.RefreshAsync([], false, Cancellation);
        Assert.Empty((await fromTasks.LoadAsync([], Cancellation))!.Edits);
        var requests = harness.Requests.Count;
        await page.RefreshAsync([], false, Cancellation);
        Assert.Equal(requests, harness.Requests.Count);
    }

    [Fact]
    public async Task AFailedValidationSaysWhy()
    {
        harness.On("GET async-tasks/t1/", """{"id": "t1", "status": "FAILURE", "error_message": "No samples"}""");
        var page = RecordPage.For(source, new RecordLink.ValidationReport("t1"));
        await page.RefreshAsync([], false, Cancellation);
        Assert.Equal(new NoticeItem("No samples", BadgeTone.Critical), Assert.Single((await page.LoadAsync([], Cancellation))!.Sections[0].Items));
    }

    [Fact]
    public async Task ColumnsAreOverriddenFromAFileAfterMappingAndPreview()
    {
        await SaveAsync(table, Column(5, 1), Column(6, 2));
        harness.On("POST metadata-tables/2/suggest_column_mapping/", """
                {"fileHeaders": [{"fileColIndex": 0, "header": "comment[c5]"}, {"fileColIndex": 1, "header": "organism"}, {"fileColIndex": 2, "header": "notes"}],
                 "tableColumns": [{"columnId": 5, "columnName": "comment[c5]", "columnPosition": 1}, {"columnId": 6, "columnName": "comment[c6]", "columnPosition": 2}],
                 "suggestedMapping": [{"fileColIndex": 0, "columnId": 5}, {"fileColIndex": 1, "columnId": null}, {"fileColIndex": 2, "columnId": null}],
                 "fileRowCount": 3, "tableSampleCount": 4}
                """)
            .On("POST metadata-tables/2/preview_column_override/", """
                {"columnsMatched": [{"columnId": 6, "columnName": "comment[c6]", "fileHeader": "comment[c5]", "newValue": "liver", "newModifiers": [{"samples": "2-3", "value": "brain"}]}],
                 "columnsToAdd": [{"fileHeader": "organism", "newValue": "yeast", "newModifiers": [], "warning": "'organism' will be created."}],
                 "warnings": ["File has 3 rows"], "sampleCountMismatch": true, "fileRowCount": 3}
                """)
            .On("POST metadata-tables/2/commit_column_override/", """{"message": "Column override applied", "columnsUpdated": 1, "columnsAdded": 1, "warnings": []}""")
            .On("GET metadata-tables/2/", """
                {"id": 2, "name": "Slides", "sample_count": 4, "version": "1.0", "is_published": false, "can_edit": true, "columns": [
                  {"id": 6, "name": "comment[c6]", "type": "comment", "value": "liver", "column_position": 0, "mandatory": false, "hidden": false, "readonly": false, "not_applicable": false, "not_available": false, "staff_only": false}]}
                """);
        var (form, values) = await OpenAsync(new RecordEdit.OverrideColumns(2));
        Assert.Equal("File is needed.", form.ProblemWith(values));
        values["file"] = await FileAsync([.. Encoding.UTF8.Preamble, .. "comment[c5]\torganism\tnotes"u8]);
        values["updatesSamples"] = false;
        var mapping = (await form.SubmitAsync(values, Cancellation)).Next!;
        Assert.Contains("name=\"algorithm\"\r\n\r\nname", harness.Requests[^1].Body, StringComparison.Ordinal);
        Assert.Contains("\r\n\r\ncomment[c5]\torganism", harness.Requests[^1].Body, StringComparison.Ordinal);

        values = mapping.CreateValues();
        Assert.Equal(
            "3 rows in the file, 4 samples in the table. 3 of 3 file columns will be used, 2 as new columns.", mapping.Preview!(values).Summary);
        values["mapping"] = values.Mapping("mapping")
            .With(0, new ColumnOverrideChoice.Existing(6))
            .With(2, new ColumnOverrideChoice.Ignore());
        var preview = (await mapping.SubmitAsync(values, Cancellation)).Next!;
        AssertSent(normalises: "false");

        var shown = preview.Preview!(preview.CreateValues());
        Assert.True(shown.CanSubmit);
        Assert.Equal(
            ["Warnings", "File has 3 rows", "Columns to update (1)", "comment[c6]|Default: liver|samples 2-3: brain", "Columns to add (1)",
                "organism|Default: yeast|'organism' will be created."],
            shown.Lines.Select(line => $"{line.Title}|{line.Detail}|{line.Note}".TrimEnd('|')));
        var report = (await preview.SubmitAsync(preview.CreateValues(), Cancellation)).Report!;
        Assert.Equal(new EditReport("Columns updated", "1 updated, 1 added.\nColumn override applied"), report);
        AssertSent(normalises: "true", back: harness.Requests.Count - harness.Requests.ToList().FindIndex(request => request.Route.Contains("commit", StringComparison.Ordinal)));
        Assert.Equal("liver", await harness.ReadAsync(context => context.MetadataColumns.Select(row => row.Value).SingleAsync(Cancellation)));

        void AssertSent(string normalises, int back = 1)
        {
            var body = harness.Requests[^back].Body;
            Assert.Contains("""[{"fileColIndex":0,"columnId":6},{"fileColIndex":1,"columnId":null}]""", body, StringComparison.Ordinal);
            Assert.Contains("name=\"update_value\"\r\n\r\ntrue", body, StringComparison.Ordinal);
            Assert.Contains("name=\"update_modifiers\"\r\n\r\nfalse", body, StringComparison.Ordinal);
            Assert.Contains($"name=\"normalize_ontology\"\r\n\r\n{normalises}", body, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task AnOverrideThatChangesNothingCannotBeApplied()
    {
        await SaveAsync(table, Column(5, 1));
        harness.On("POST metadata-tables/2/suggest_column_mapping/", """
                {"fileHeaders": [{"fileColIndex": 0, "header": "a"}], "tableColumns": [], "suggestedMapping": [{"fileColIndex": 0, "columnId": null}]}
                """)
            .On("POST metadata-tables/2/preview_column_override/", """{"columnsMatched": [], "columnsToAdd": [], "warnings": []}""");
        var (form, values) = await OpenAsync(new RecordEdit.OverrideColumns(2));
        values["file"] = await FileAsync([]);
        Assert.Equal("That file is empty.", (await Assert.ThrowsAsync<SyncException>(() => form.SubmitAsync(values, Cancellation))).Message);
        Assert.Empty(harness.Requests);
        values["file"] = await FileAsync([.. "a\nb"u8]);
        var mapping = (await form.SubmitAsync(values, Cancellation)).Next!;
        values = mapping.CreateValues();
        Assert.Equal("1 of 1 file columns will be used, 1 as new columns.", mapping.Preview!(values).Summary);
        var preview = (await mapping.SubmitAsync(values, Cancellation)).Next!;
        var shown = preview.Preview!(preview.CreateValues());
        Assert.Equal(("No columns would change.", false, 0), (shown.Summary, shown.CanSubmit, shown.Lines.Count));
        values["mapping"] = values.Mapping("mapping").With(0, new ColumnOverrideChoice.Ignore());
        Assert.False(mapping.Preview!(values).CanSubmit);
    }

    [Fact]
    public async Task ColumnsAreReorderedOnceTheServerIsDone()
    {
        await SaveAsync(table, Column(5, 1), Column(6, 2));
        var checks = 0;
        harness.On("GET schemas/", """
                {"count": 3, "results": [{"id": 1, "name": "base", "display_name": "A base"}, {"id": 2, "name": "human", "display_name": "Human", "usable_alone": true},
                 {"id": 3, "name": "ms-proteomics", "display_name": "MS proteomics", "usable_alone": true}]}
                """)
            .On("POST metadata-tables/2/reorder_columns_by_schema_async/", Queued)
            .On("GET async-tasks/t1/", (_, _) => StubHandler.Json($$"""{"id": "t1", "status": "{{(++checks == 1 ? "STARTED" : "SUCCESS")}}"}"""))
            .On("GET metadata-tables/2/", """
                {"id": 2, "name": "Slides", "sample_count": 4, "version": "1.0", "is_published": false, "can_edit": true, "columns": [
                  {"id": 6, "name": "comment[c6]", "type": "comment", "value": "x", "column_position": 0, "mandatory": false, "hidden": false, "readonly": false, "not_applicable": false, "not_available": false, "staff_only": false},
                  {"id": 5, "name": "comment[c5]", "type": "comment", "value": "x", "column_position": 1, "mandatory": false, "hidden": false, "readonly": false, "not_applicable": false, "not_available": false, "staff_only": false}]}
                """);
        var (form, values) = await OpenAsync(new RecordEdit.ReorderColumns(2));
        Assert.Equal(["Human", "MS proteomics", "A base"], Assert.IsType<ChecklistField>(form.Fields[0]).Options.Select(option => option.Label));
        Assert.Equal(["3"], values.Chosen("schemas"));
        values["schemas"] = new RowList<string>(["2", "3"]);
        Assert.True((await form.SubmitAsync(values, Cancellation)).Refreshes);
        Assert.Contains(harness.Requests, request => request.Body == """{"schema_ids":[2,3]}""");
        Assert.Equal(2, checks);
        var page = (await RecordPage.For(source, Table).LoadAsync([], Cancellation))!;
        Assert.Equal(["comment[c6]", "comment[c5]"], page.Sheet!.Columns.Select(column => column.Title));
        Assert.Empty(page.Badges);
    }

    [Fact]
    public async Task AReorderCanFailOrBeLeftRunning()
    {
        await SaveAsync(table, Column(5, 1));
        harness.On("GET schemas/", """{"count": 1, "results": [{"id": 3, "name": "ms-proteomics"}]}""")
            .On("POST metadata-tables/2/reorder_columns_by_schema_async/", Queued)
            .On("GET async-tasks/t1/", """{"id": "t1", "status": "FAILURE", "error_message": ""}""")
            .On("GET metadata-tables/2/", """
                {"id": 2, "name": "Slides", "sample_count": 4, "version": "1.0", "is_published": false, "can_edit": true, "columns": []}
                """);
        var (form, values) = await OpenAsync(new RecordEdit.ReorderColumns(2));
        Assert.Equal("Reordering failed.", (await Assert.ThrowsAsync<SyncException>(() => form.SubmitAsync(values, Cancellation))).Message);

        using var leaving = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        harness.On("GET async-tasks/t1/", (_, _) =>
        {
            leaving.Cancel();
            return StubHandler.Json("""{"id": "t1", "status": "STARTED"}""");
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => form.SubmitAsync(values, leaving.Token));
        Assert.Equal("Reordering", Assert.Single((await RecordPage.For(source, Table).LoadAsync([], Cancellation))!.Badges).Text);
    }

    [Theory]
    [InlineData(true, "Export|Import SDRF|Validate SDRF|Override Columns from File|Reorder by Schema|Async Tasks")]
    [InlineData(false, "Export|Async Tasks")]
    public async Task TheTableOffersItsFileTools(bool canEdit, string tools)
    {
        table.CanEdit = canEdit;
        await SaveAsync(table, Column(5, 1));
        var offered = (await RecordPage.For(source, Table).LoadAsync([], Cancellation))!.Edits.Select(option => option.Label);
        Assert.Equal(tools, string.Join('|', offered.Where(label => tools.Split('|').Contains(label))));
        Assert.Equal(canEdit, offered.Contains("Import SDRF"));
    }

    private static string Row(string id, string type, string status, string error = "") =>
        $$"""
          {"id": "{{id}}", "task_type": "{{type}}", "task_type_display": "{{(type == "EXPORT_SDRF" ? "Export SDRF" : type)}}", "status": "{{status}}", "metadata_table": 2,
           "metadata_table_name": "Slides", "progress_percentage": 40, "progress_description": "Reading", "created_at": "1970-01-01T00:00:00Z", "error_message": "{{error}}"}
          """;

    private static CachedMetadataColumn Column(long id, int position) => new()
    {
        ServerId = id, MetadataTableServerId = 2, Name = $"comment[c{id}]", Type = "comment", Value = "x", ColumnPosition = position,
    };

    private async Task<string> FileAsync(byte[] data)
    {
        var path = Path.Combine(harness.Notebook.Paths.Directory, "table.sdrf.tsv");
        await File.WriteAllBytesAsync(path, data, Cancellation);
        return path;
    }

    private async Task<(EditForm Form, FormValues Values)> OpenAsync(RecordEdit edit)
    {
        var form = await new RecordEditor(source).OpenAsync(edit, Cancellation);
        return (form, form.CreateValues());
    }

    private async Task<EditResult> RunAsync(RecordEdit edit)
    {
        var (form, values) = await OpenAsync(edit);
        return await form.SubmitAsync(values, Cancellation);
    }

    private Task SaveAsync(params object[] rows) => harness.SaveAsync([new InstanceMetadata { CurrentUserId = 3 }, .. rows]);
}

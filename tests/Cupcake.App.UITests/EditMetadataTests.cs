using Cupcake.Core.Auth;
using Cupcake.Core.Navigation;
using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks.Entities;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Xunit;

namespace Cupcake.App.UITests;

[Collection("Cupcake app")]
public sealed class EditMetadataTests
{
    private const string Column = "characteristics[organism]";

    [Fact]
    public void ColumnAndSampleValuesAreEditedOffline()
    {
        using var app = BrowseTests.OpenSample();
        app.Open(AppSection.Jobs);
        app.OpenRow(SampleNotebook.Job);
        app.OpenLink("Time course samples");
        app.SwitchTo("Time course samples");
        app.WaitForDetail("Time course samples");
        app.ChooseItem("DetailPicker", "Grouped");
        app.PressEdit($"Edit Value, {Column}");
        app.EnterText("valueField", "mus musculus");
        app.Submit();
        app.WaitForText("mus musculus · all samples");
        app.ChooseEdit("Edit Samples", Column);
        app.EnterText("valueField", "rattus norvegicus");
        app.Enter("samplesField", "40");
        app.Press("PrimaryButton");
        app.WaitForText("Enter sample numbers from 1 to 12.");
        app.Enter("samplesField", "2-3");
        app.Submit();
        app.WaitForText("mus musculus · samples 1, 4 to 12\nrattus norvegicus · samples 2 to 3");
    }

    [Fact]
    public void TheGridFillsReplacesAndUndoes()
    {
        const string Source = "source name";
        using var app = BrowseTests.OpenSample();
        app.Open(AppSection.Jobs);
        app.OpenRow(SampleNotebook.Job);
        app.OpenLink("Time course samples");
        app.SwitchTo("Time course samples");
        app.WaitForText("1 · sample 01");
        app.Toggle("SelectRangeButton");
        app.PressCell(Source, 1);
        app.PressCell(Source, 4);
        app.WaitForText("source name · samples 1 to 4");
        app.Press("SheetFillSeries");
        app.WaitForText("sample 01, sample 02, sample 03, sample 04");
        app.Submit();
        app.WaitForText("4 · sample 04");
        app.WaitForText("Fill Series: 3 cells updated");
        app.Press("SheetUndo");
        app.WaitForCell(Source, 4, "empty");
        app.Press("SheetRedo");
        app.WaitForCell(Source, 4, "sample 04");

        app.Toggle("SelectRangeButton");
        app.PressCell(Column, 2);
        app.WaitForText("Only sample 2 gets this value.");
        app.EnterText("valueField", "mus musculus");
        app.Submit();
        app.WaitForCell(Column, 2, "mus musculus");
        app.WaitForCell(Column, 3, "homo sapiens");

        app.Press("SheetFindAndReplace");
        app.SelectOption("The whole table");
        app.Enter("findField", "sample 0");
        app.Enter("replaceField", "S");
        app.WaitForText("Will replace 4 cells in 1 column");
        app.Submit();
        app.WaitForCell(Source, 4, "S4");

        app.PressCell(Column, 5);
        app.Dismiss();
        app.Press("SheetPaste");
        app.Enter("pastedField", "danio rerio\nyeast");
        app.WaitForText("2 cells will change");
        if (Environment.GetEnvironmentVariable(ManualScreenshots.DirectoryVariable) is { Length: > 0 } directory)
        {
            new ManualScreenshots(directory).Save(
                app.Window, "gui-windows", "paste-metadata-cells", "Pasting cells copied from Excel shows every change before it is saved.");
        }

        app.Submit();
        app.WaitForCell(Column, 6, "yeast");
    }

    [Fact]
    public void TheGridWorksFromTheKeyboard()
    {
        using var app = BrowseTests.OpenSample();
        app.Open(AppSection.Jobs);
        app.OpenRow(SampleNotebook.Job);
        app.OpenLink("Time course samples");
        app.SwitchTo("Time course samples");
        app.StretchDown("source name", 1);
        app.WaitForText("source name · samples 1 to 2");
        app.PressKeys("source name", 2, VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_D);
        app.WaitForCell("source name", 2, "sample 01");
        app.PressKeys("source name", 2, VirtualKeyShort.RIGHT);
        app.WaitForText($"{Column} · sample 2");
        app.PressKeys(Column, 2, VirtualKeyShort.DELETE);
        app.WaitForCell(Column, 2, "empty, Required");
        app.PressKeys(Column, 2, VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_Z);
        app.WaitForCell(Column, 2, "homo sapiens");
        app.PressKeys(Column, 2, VirtualKeyShort.TAB);
        app.WaitForText("source name · sample 3");
        app.PressKeys("source name", 3, VirtualKeyShort.ENTER);
        app.WaitForText("Only sample 3 gets this value.");
    }

    [Fact]
    public void AColumnIsAutofilledAndUndone()
    {
        using var app = BrowseTests.OpenSample();
        app.Open(AppSection.Jobs);
        app.OpenRow(SampleNotebook.Job);
        app.OpenLink("Time course samples");
        app.SwitchTo("Time course samples");
        app.WaitForText("1 · sample 01");
        app.ChooseEdit("Autofill", "source name");
        app.Enter("textField", "liver {n}");
        app.Enter("samplesField", "2-12");
        app.WaitForText("11 samples will be filled");
        if (Environment.GetEnvironmentVariable(ManualScreenshots.DirectoryVariable) is { Length: > 0 } directory)
        {
            new ManualScreenshots(directory).Save(
                app.Window, "gui-windows", "autofill-metadata-column", "Autofill numbers the samples of a column from a template or a range.");
        }

        app.Submit();
        app.WaitForText("Autofill: 11 cells updated");
        app.WaitForText("4 · liver 4");
        app.Press("SheetUndo");
        app.WaitForCell("source name", 4, "empty");
        app.ChooseEdit("Autofill", "source name");
        app.SelectOption("Range");
        app.EnterNumber("startField", 5);
        app.WaitForText("12 samples will be filled");
        app.Submit();
        app.WaitForCell("source name", 6, "10");
    }

    [Fact]
    public void ALargeTableScrollsWithItsHeadings()
    {
        const int Columns = 40;
        const int Samples = 500;
        using var app = BrowseTests.OpenSample();
        app.Restart(() => app.ChangeOfflineNotebook(async context =>
        {
            (await context.MetadataTables.FindAsync(1L))!.SampleCount = Samples;
            context.AddRange(Enumerable.Range(3, Columns).Select(id => new CachedMetadataColumn
            {
                ServerId = id, MetadataTableServerId = 1, Name = $"comment[c{id}]", Type = "comment", ColumnPosition = id,
                Modifiers = [.. Enumerable.Range(1, Samples).Select(sample => new MetadataColumnModifier($"{sample}", $"v{id}-{sample}"))],
            }));
        }));
        app.Open(AppSection.Jobs);
        app.OpenRow(SampleNotebook.Job);
        app.OpenLink("Time course samples");
        app.SwitchTo("Time course samples");
        app.WaitForCell(Column, 1, "homo sapiens");
        var scroll = app.WaitFor("SheetGrid").Patterns.Scroll.Pattern;
        scroll.SetScrollPercent(100, 100);
        app.WaitForCell($"comment[c{Columns + 2}]", Samples, $"v{Columns + 2}-{Samples}");
        app.WaitForText($"Sample {Samples}");
        app.WaitForText($"comment[c{Columns + 2}]");
        app.PressKeys($"comment[c{Columns + 2}]", Samples, VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_A);
        app.WaitForText($"source name to comment[c{Columns + 2}] · samples 1 to {Samples}");
        app.Enter("ColumnSearch", "organism");
        app.WaitForNoText("source name");
        app.WaitForCell(Column, 1, "homo sapiens");
    }

    [Fact]
    public async Task AMetadataTableIsMadeFromATemplateOnTheServer()
    {
        var server = Environment.GetEnvironmentVariable("CUPCAKE_TEST_SERVER");
        Assert.SkipWhen(string.IsNullOrEmpty(server), "CUPCAKE_TEST_SERVER is not set.");
        Assert.True(new Uri(server!).IsLoopback, "This test signs in, so it only runs against a backend on this computer.");
        var name = $"Digest {Guid.NewGuid():N}"[..14];
        await AddTemplatesAsync(new Uri(server!), name);
        using var app = new CupcakeAppDriver();
        app.SignIn(server!, "recorder");
        app.Open(AppSection.Settings);
        Retry.WhileFalse(
            () => app.WaitFor("LastSynced").Name.StartsWith("Last synced at", StringComparison.Ordinal), TimeSpan.FromSeconds(30), throwOnTimeout: true);
        app.Open(AppSection.Jobs);
        app.PressEdit("New Job");
        app.Enter("nameField", name);
        app.Submit();
        app.WaitForDetail(name);
        app.PressEdit("Create from Template, Metadata Table");
        app.SelectOption($"{name} (personal, 0 columns)");
        app.EnterNumber("samplesField", 4);
        app.Submit();
        app.OpenLink($"{name} - Metadata");
        app.SwitchTo($"{name} - Metadata");
        app.WaitForDetail($"{name} - Metadata");
        app.ChooseItem("DetailPicker", "Grouped");
        app.PressEdit("Add Column, Columns (0)");
        app.EnterText("columnField", Column);
        app.ChooseSuggestion(Column);
        app.Submit();
        app.PressEdit($"Edit Value, {Column}");
        app.EnterText("valueField", "homo sapiens");
        app.Submit();
        app.WaitForText("homo sapiens · all samples");
        app.PressEdit("Edit Table");
        app.EnterNumber("samplesField", 6);
        app.Submit();
        app.ChooseEdit("Edit Samples", Column);
        app.Enter("samplesField", "5-6");
        app.EnterText("valueField", "mus musculus");
        app.Submit();
        app.WaitForText("homo sapiens · samples 1 to 4\nmus musculus · samples 5 to 6");
        if (Environment.GetEnvironmentVariable(ManualScreenshots.DirectoryVariable) is { Length: > 0 } directory)
        {
            new ManualScreenshots(directory).Save(
                app.Window,
                "gui-windows",
                "edit-metadata-table",
                "A job's metadata table lists each SDRF column with its values, the samples they apply to and anything that needs attention.");
        }

        app.PressEdit("New Sample Pool, Sample Pools");
        app.Enter("nameField", "Pool A");
        app.Enter("pooledOnlyField", "1-3");
        app.Submit();
        app.WaitForText("Only in this pool: 1-3");
        app.ChooseItem("DetailPicker", "Grid");
        app.PressEdit("Sample Pools (1)");
        app.WaitForDetail($"Sample Pools of {name} - Metadata");
        app.WaitForText("Values of Pool A");
        app.Press("BackButton");
        app.ChooseEdit("Autofill", Column);
        app.SelectOption("Advanced: combinations in several columns");
        app.EnterNumber("targetField", 6);
        app.Press("AddVariation");
        app.ChooseItem("VariationColumn", Column);
        app.ChooseItem("VariationKind", "List");
        app.Enter("VariationValues", "yeast, rat");
        app.WaitForText("Fills samples 1 to 6 in 1 column.");
        app.Press("PrimaryButton");
        app.WaitForText("Modified 6 samples across 1 column.");
        app.Press("CloseButton");
        app.WaitForCell(Column, 6, "rat");
        app.ChooseEdit("Find & Replace", Column);
        app.Enter("findField", "rat");
        app.Enter("replaceField", "danio rerio");
        app.Press("PrimaryButton");
        app.WaitForText("3 samples updated.");
        app.Press("CloseButton");
        app.WaitForCell(Column, 6, "danio rerio");
        app.ChooseItem("DetailPicker", "Grouped");
        app.PressEdit("Edit Table");
        app.EnterNumber("samplesField", 4);
        app.Press("PrimaryButton");
        app.WaitForText("Reduce Anyway");
        app.Submit();
        app.WaitForText("yeast · samples 1, 3\ndanio rerio · samples 2, 4");
    }

    [Fact]
    public async Task ATableIsExportedImportedAndValidated()
    {
        var server = Environment.GetEnvironmentVariable("CUPCAKE_TEST_SERVER");
        Assert.SkipWhen(string.IsNullOrEmpty(server), "CUPCAKE_TEST_SERVER is not set.");
        Assert.True(new Uri(server!).IsLoopback, "This test signs in, so it only runs against a backend on this computer.");
        var name = $"Export {Guid.NewGuid():N}"[..15];
        await AddTemplatesAsync(new Uri(server!), name);
        using var app = new CupcakeAppDriver();
        app.SignIn(server!, "recorder");
        app.Open(AppSection.Settings);
        Retry.WhileFalse(
            () => app.WaitFor("LastSynced").Name.StartsWith("Last synced at", StringComparison.Ordinal), TimeSpan.FromSeconds(30), throwOnTimeout: true);
        app.Open(AppSection.Jobs);
        app.PressEdit("New Job");
        app.Enter("nameField", name);
        app.Submit();
        app.WaitForDetail(name);
        app.PressEdit("Create from Template, Metadata Table");
        app.SelectOption($"{name} (personal, 0 columns)");
        app.EnterNumber("samplesField", 3);
        app.Submit();
        app.OpenLink($"{name} - Metadata");
        app.SwitchTo($"{name} - Metadata");
        app.WaitForDetail($"{name} - Metadata");
        app.ChooseItem("DetailPicker", "Grouped");
        app.PressEdit("Add Column, Columns (0)");
        app.EnterText("columnField", Column);
        app.ChooseSuggestion(Column);
        app.Submit();
        app.PressEdit($"Edit Value, {Column}");
        app.EnterText("valueField", "homo sapiens");
        app.Submit();
        app.WaitForText("homo sapiens · all samples");

        app.ChooseEdit("Share");
        app.Press("GenerateLinkButton");
        app.WaitForText("Anyone with this link can view this table without signing in. They can't edit it.");
        app.Press("CopyLinkButton");
        app.WaitForText("Link copied.");
        Capture("share-table", "A metadata table can be shared with a read-only link that opens without signing in.");
        var link = app.WaitFor("TableShareLink").Patterns.Value.Pattern.Value.Value;
        var address = new Uri(server!);
        Assert.StartsWith($"{address.GetLeftPart(UriPartial.Authority)}/#/shared/", link, StringComparison.Ordinal);
        using var visitor = new HttpClient { BaseAddress = address };
        var shared = $"shared-tables/{link.Split('/')[^1]}/";
        Assert.Contains("homo sapiens", await visitor.GetStringAsync(shared, TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Contains("homo sapiens", await SharedPage.ReadAsync(link, TestContext.Current.CancellationToken), StringComparison.Ordinal);
        app.Press("RevokeLinkButton");
        app.WaitForText("Generate a read-only link anyone can open to view this table, without needing an account.");
        using var revoked = await visitor.GetAsync(shared, TestContext.Current.CancellationToken);
        Assert.Equal(System.Net.HttpStatusCode.NotFound, revoked.StatusCode);
        var closed = await SharedPage.ReadAsync(link, TestContext.Current.CancellationToken);
        Assert.Contains("app-root", closed, StringComparison.Ordinal);
        Assert.DoesNotContain("homo sapiens", closed, StringComparison.Ordinal);
        app.Press("CloseButton");

        app.ChooseEdit("Export");
        app.WaitForText("Name Cupcake in the SDRF");
        app.Press("PrimaryButton");
        app.WaitForText("Check Async Tasks for progress and to download the file.");
        app.Press("CloseButton");
        app.ChooseEditStarting("Async Tasks");
        app.PressEdit("Download, Export SDRF File");
        var path = Path.Combine(app.OfflinePaths.Directory, "exported.sdrf.tsv");
        Directory.CreateDirectory(app.OfflinePaths.Directory);
        app.SaveFileAs(path);
        var text = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        Assert.Contains("homo sapiens", text, StringComparison.Ordinal);
        await File.WriteAllTextAsync(path, text.Replace("homo sapiens", "mus musculus", StringComparison.Ordinal), TestContext.Current.CancellationToken);

        app.Press("BackButton");
        app.WaitForDetail($"{name} - Metadata");
        app.ChooseEdit("Import SDRF");
        app.Enter("FilePath", path);
        app.Press("PrimaryButton");
        app.WaitForText("The table updates when the server has finished. Check Async Tasks for progress.");
        app.Press("CloseButton");
        app.WaitForText("mus musculus · all samples");

        await File.WriteAllTextAsync(
            path, $"{Column}\tcomment[notes]\tunused\nrattus norvegicus\tfirst\tx\nrattus norvegicus\tsecond\tx\nmus musculus\tfirst\tx\n",
            TestContext.Current.CancellationToken);
        app.ChooseEdit("Override Columns from File");
        app.Enter("FilePath", path);
        app.Press("PrimaryButton");
        app.WaitForText("3 rows in the file, 3 samples in the table. 3 of 3 file columns will be used, 2 as new columns.");
        app.ChooseItem("ColumnTarget2", "Ignore");
        app.WaitForText("3 rows in the file, 3 samples in the table. 2 of 3 file columns will be used, 1 as new columns.");
        Capture("override-columns", "Each column of the file replaces a table column, becomes a new one or is ignored.");
        app.Press("PrimaryButton");
        app.WaitForText("Columns to add (1)");
        Capture("override-columns-preview", "The preview lists every column that will change before anything is saved.");
        app.Press("PrimaryButton");
        app.WaitForText("Columns updated");
        app.Press("CloseButton");
        app.WaitForText("rattus norvegicus · samples 1 to 2\nmus musculus · sample 3");
        app.ChooseEdit("Reorder by Schema");
        app.WaitForText("Columns move into the order the chosen SDRF schemas define. Columns no schema mentions keep their order at the end.");
        Capture("reorder-by-schema", "Columns can be put in the order the SDRF schemas define.");
        app.Submit();

        app.ChooseEdit("Validate SDRF");
        app.WaitForText("Skip ontology lookups (faster)");
        Capture("validate-sdrf", "Validation checks a metadata table against the SDRF schemas you pick.");
        app.Toggle("skipsOntologyField");
        app.Submit();
        app.WaitForText("Needs attention");
        Capture("sdrf-validation-report", "The validation report lists every problem with its place in the table.");
        app.Press("PrimaryButton");
        app.WaitForText("Skip ontology lookups (faster)");
        app.Submit();
        app.WaitForText("Needs attention");
        app.CloseRecordDialog();
        app.WaitForDetail($"{name} - Metadata");
        app.ChooseEdit("Reorder by Schema");
        app.Enter("OptionSearch", "missing file");
        app.SelectOption("Schema with a missing file");
        app.Press("PrimaryButton");
        app.WaitForTextStarting("Column reordering failed");
        app.Press("CloseButton");
        app.WaitForNoText("Reordering");
        app.ChooseEditStarting("Async Tasks");
        app.PressFirstEdit("View Report");
        app.WaitForText("Needs attention");
        app.CloseRecordDialog();
        app.WaitForText("Tasks");
        Capture("async-tasks", "Async Tasks lists the exports, imports and validations the server is working on.");
        app.PressEdit("Clear Completed");
        app.WaitForText("No tasks found.");

        void Capture(string file, string caption)
        {
            if (Environment.GetEnvironmentVariable(ManualScreenshots.DirectoryVariable) is { Length: > 0 } directory)
            {
                new ManualScreenshots(directory).Save(app.Window, "gui-windows", file, caption);
            }
        }
    }

    internal static async Task AddTemplatesAsync(Uri server, string name)
    {
        var cancellation = TestContext.Current.CancellationToken;
        using var http = new HttpClient();
        var client = new ApiClient(http, server);
        var auth = new AuthService(client);
        var login = await auth.LoginAsync("recorder", "cupcake-test-password", cancellation);
        var device = await auth.CreateDeviceTokenAsync(login, "Cupcake Windows (UI TESTS)", cancellation);
        var authorization = AuthService.DeviceAuthorization(device.Token);
        await client.SendAsync<CreateColumnTemplateRequest, MetadataColumnTemplateDto>(
            HttpMethod.Post,
            "column-templates/",
            new CreateColumnTemplateRequest { Name = Column, ColumnName = Column, ColumnType = "characteristics" },
            null,
            authorization,
            cancellation);
        await client.SendAsync<CreateMetadataTableTemplateRequest, MetadataTableTemplateDto>(
            HttpMethod.Post,
            "metadata-table-templates/",
            new CreateMetadataTableTemplateRequest { Name = name },
            null,
            authorization,
            cancellation);
    }
}

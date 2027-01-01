using Cupcake.Core.Navigation;
using FlaUI.Core.Tools;
using Xunit;

namespace Cupcake.App.UITests;

[Collection("Cupcake app")]
public sealed class SdrfEditorTests
{
    private const string Editor = "SDRF Metadata Editor";
    private const string Organism = "organism";
    private const string Template = "New from SDRF Template, Local SDRF Files";
    private const string Blank = "New Blank SDRF, Local SDRF Files";

    [Fact]
    public async Task DocumentsAreMadeEditedAndExportedWithoutSigningIn()
    {
        using var app = new CupcakeAppDriver();
        app.Press("SdrfEditorButton");
        app.SwitchTo(Editor);
        app.WaitForText("No Local SDRF Files Yet\nCreate a table from a bundled sdrf-pipelines template or open an existing .sdrf.tsv file offline without signing in.");
        app.PressEdit(Template);
        app.WaitForText("sdrf-pipelines Templates (14)");
        Capture(app, "sdrf-new-from-template", "A local SDRF document starts from a bundled sdrf-pipelines template, without signing in.");
        app.Enter("nameField", "Offline digest");
        app.EnterNumber("samplesField", 3);
        app.Submit();

        app.SwitchTo("Offline digest");
        app.WaitForText("3 · sample 3");
        app.PressCell(Organism, 2);
        app.WaitForText("Only sample 2 gets this value.");
        app.EnterText("valueField", "homo sapiens");
        app.Submit();
        app.WaitForCell(Organism, 2, "homo sapiens");
        app.Press("SheetUndo");
        app.WaitForCell(Organism, 2, "empty");
        app.Press("SheetRedo");
        app.WaitForCell(Organism, 2, "homo sapiens");
        app.EnterNumber("SampleCount", 4);
        app.WaitForText("4 · sample 4");
        Capture(app, "sdrf-document", "The SDRF Metadata Editor fills in a local document and marks the values it still needs.");

        app.PressEdit("Add Column");
        app.Enter("nameField", "factor value[dose]");
        app.Submit();
        app.ChooseItem("DetailPicker", "Grouped");
        app.Enter("ColumnSearch", "dose");
        app.ChooseEdit("Remove Column", "dose");
        app.Submit();
        app.WaitForText("No columns match.");
        app.Enter("ColumnSearch", "");
        app.PressEdit("Attach to Job");
        app.WaitForText("Sign In Required");
        app.Press("CloseButton");

        app.PressEdit("Export TSV");
        app.Press("PrimaryButton");
        var directory = Directory.CreateTempSubdirectory("cupcake-ui-sdrf-");
        try
        {
            var path = Path.Combine(directory.FullName, "digest.sdrf.tsv");
            app.SaveFileAs(path);
            Assert.Contains("homo sapiens", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken), StringComparison.Ordinal);

            app.SwitchTo(Editor);
            app.WaitForText("Offline digest");
            Capture(app, "sdrf-documents", "The SDRF Metadata Editor lists the documents kept on this computer.");
            app.PressEdit("Open SDRF File…, Local SDRF Files");
            app.Enter("FilePath", path);
            app.Submit();
            app.SwitchTo("digest.sdrf");
            app.ChooseItem("DetailPicker", "Grid");
            app.WaitForCell(Organism, 2, "homo sapiens");
        }
        finally
        {
            directory.Delete(recursive: true);
        }

        app.SwitchTo(Editor);
        app.ChooseEdit("Delete", "Offline digest");
        app.Submit();
        app.WaitForNoText("Offline digest");
        app.WaitForNoWindow("Offline digest");
        app.WaitForText("digest.sdrf");
    }

    [Fact]
    public void TheSideMenuOpensTheEditorAndKeepsTheSection()
    {
        using var app = new CupcakeAppDriver();
        app.ContinueOffline();
        app.Open(AppSection.Sessions);
        app.PressEnterOn("SdrfEditorItem");
        app.SwitchTo(Editor);
        app.WaitFor("DetailTitle");
        app.SwitchTo("Cupcake");
        Assert.Equal(AppSection.Sessions.Label(), app.SectionTitle);
    }

    [Fact]
    public void ADocumentIsAttachedToANewJobAndThenReplacesItsTable()
    {
        var server = Environment.GetEnvironmentVariable("CUPCAKE_TEST_SERVER");
        Assert.SkipWhen(string.IsNullOrEmpty(server), "CUPCAKE_TEST_SERVER is not set.");
        Assert.True(new Uri(server!).IsLoopback, "This test signs in, so it only runs against a backend on this computer.");
        var name = $"Attach {Guid.NewGuid():N}"[..15];
        using var app = new CupcakeAppDriver();
        app.SignIn(server!, "recorder");
        app.Open(AppSection.Settings);
        Retry.WhileFalse(
            () => app.WaitFor("LastSynced").Name.StartsWith("Last synced at", StringComparison.Ordinal), TimeSpan.FromSeconds(30), throwOnTimeout: true);
        app.Open(AppSection.Jobs);
        app.PressEdit("Local SDRF Files");
        app.SwitchTo(Editor);
        app.PressEdit(Blank);
        app.Enter("nameField", name);
        app.EnterNumber("samplesField", 2);
        app.Submit();
        app.SwitchTo(name);
        app.PressCell(Organism, 1);
        app.EnterText("valueField", "homo sapiens");
        app.Submit();
        app.WaitForCell(Organism, 1, "homo sapiens");
        app.PressEdit("Attach to Job");
        app.WaitForText("A new job");
        app.Enter("nameField", name);
        Capture(app, "sdrf-attach", "A local SDRF document can be attached to a new or existing job.");
        app.Submit();
        app.WaitForText($"Attached to {name}");

        app.SwitchTo("Cupcake");
        app.OpenRow(name);
        app.WaitForDetail(name);
        app.OpenLink($"{name} - Metadata");
        app.SwitchTo($"{name} - Metadata");
        app.WaitForDetail($"{name} - Metadata");
        app.WaitForCell("characteristics[organism]", 1, "homo sapiens");

        app.SwitchTo(name);
        app.PressEdit("Attach to Job");
        app.SelectOption("An existing job");
        app.SelectOption(name);
        app.Press("PrimaryButton");
        app.WaitForText("Replace Table");
        app.Dismiss();
    }

    private static void Capture(CupcakeAppDriver app, string name, string caption)
    {
        if (Environment.GetEnvironmentVariable(ManualScreenshots.DirectoryVariable) is { Length: > 0 } directory)
        {
            new ManualScreenshots(directory).Save(app.Window, "gui-windows", name, caption);
        }
    }
}

using Cupcake.Core.Navigation;
using Xunit;

namespace Cupcake.App.UITests;

[Collection("Cupcake app")]
public sealed class OntologyTests
{
    private const string Release = "--reference-release";
    private const string Quiet = "--no-reference-prompt";
    private const string Editor = "SDRF Metadata Editor";

    [Fact]
    public void DataIsImportedAndSearched()
    {
        using var server = new ReferenceServer();
        using var app = new CupcakeAppDriver(Quiet, Release, server.Address);
        app.ContinueOffline();
        app.Open(AppSection.Settings);
        app.Press("OfflineOntologyDataButton");
        app.WaitForText("Species");
        app.PressNamed("ImportOntologyButton", "Import Species");
        app.WaitFor("ReferenceDataStatus");
        app.WaitForText("Re-import Species");
        app.Press("ImportAllOntologyButton");
        app.WaitForText("Re-import SDRF Schemas");
        Capture(app, "offline-ontology-data", "Offline Ontology Data downloads the lists of terms that Cupcake can suggest and check without a server.");
        app.Press("BackToSettings");

        app.Press("OntologyBrowserButton");
        app.WaitForText("Search Ontology Terms");
        app.Enter("OntologyBrowserSearch", "sapiens");
        app.WaitForText("NCBI Taxonomy (2)");
        app.WaitForText("Species (1)");
        Capture(app, "ontology-browser", "The Ontology Browser searches the imported lists of terms.");
        app.Press("OntologyDatabasesButton");
        app.PressCheck("OntologyDatabase", "NCBI Taxonomy");
        app.WaitForNoText("NCBI Taxonomy (2)");
        app.PressEscape();
        app.ChooseItem("OntologyBrowserMatch", "Starts With");
        app.WaitForText("No Results");
        app.Enter("OntologyBrowserSearch", "phos");
        app.PressNamed("OntologyResult", "Phospho");
        app.WaitForText("79.966331");
        app.WaitForText("Site: Y");
        app.CloseRecordDialog();
    }

    [Fact]
    public void TheLocalEditorSuggestsAndChecksTerms()
    {
        using var server = new ReferenceServer();
        using var app = new CupcakeAppDriver(Quiet, Release, server.Address);
        app.ContinueOffline();
        app.PressEnterOn("SdrfEditorItem");
        app.SwitchTo(Editor);
        app.PressEdit("New from SDRF Template, Local SDRF Files");
        app.Enter("nameField", "Checked");
        app.EnterNumber("samplesField", 2);
        app.Submit();
        app.SwitchTo("Checked");
        app.PressCell("organism", 1);
        app.EnterText("valueField", "hobbit");
        app.Submit();
        app.WaitForCell("organism", 1, "hobbit");
        app.SwitchTo("Cupcake");
        app.Open(AppSection.Settings);
        app.Press("OfflineOntologyDataButton");
        app.PressNamed("ImportOntologyButton", "Import Species");
        app.WaitForText("Re-import Species");
        app.SwitchTo("Checked");
        app.WaitForCell("organism", 1, "hobbit, Invalid");
        app.PressCell("organism", 2);
        app.EnterText("valueField", "sapiens");
        app.WaitForText("HUMAN \u00B7 Species");
        app.ChooseSuggestion("Homo sapiens");
        app.WaitForFieldText("valueField", "Homo sapiens");
        app.Submit();
        app.WaitForCell("organism", 2, "Homo sapiens");
        Capture(app, "ontology-check", "The SDRF Metadata Editor marks values that no imported list of terms knows.");
    }

    [Fact]
    public void PreloadingIsOfferedOnce()
    {
        using var server = new ReferenceServer();
        using var app = new CupcakeAppDriver(Release, server.Address);
        app.ContinueOffline();
        app.WaitForText("Preload Reference Data?");
        app.Press("PrimaryButton");
        app.Open(AppSection.Settings);
        app.Press("OfflineOntologyDataButton");
        app.WaitForText("Re-import SDRF Schemas");
        app.Press("BackToSettings");
        app.Press("LeaveNotebookButton");
        app.ContinueOffline();
        app.Open(AppSection.Jobs);
        app.WaitForNoText("Preload Reference Data?");
    }

    private static void Capture(CupcakeAppDriver app, string name, string caption)
    {
        if (Environment.GetEnvironmentVariable(ManualScreenshots.DirectoryVariable) is { Length: > 0 } directory)
        {
            new ManualScreenshots(directory).Save(app.Window, "gui-windows", name, caption);
        }
    }
}

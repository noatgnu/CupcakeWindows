using Cupcake.Core.Navigation;
using Xunit;

namespace Cupcake.App.UITests;

[Collection("Cupcake app")]
public sealed class RecordWindowTests
{
    private const string Organism = "characteristics[organism]";
    private const string Table = "Time course samples";

    [Fact]
    public void ATableIsEditedInItsOwnWindow()
    {
        using var app = BrowseTests.OpenSample();
        app.Open(AppSection.Jobs);
        app.OpenRow(SampleNotebook.Job);
        app.OpenLink(Table);
        app.SwitchTo(Table);
        app.WaitForDetail(Table);
        app.PressCell(Organism, 2);
        app.WaitForText("Only sample 2 gets this value.");
        app.EnterText("valueField", "mus musculus");
        app.Submit();
        app.WaitForCell(Organism, 2, "mus musculus");
        if (Environment.GetEnvironmentVariable(ManualScreenshots.DirectoryVariable) is { Length: > 0 } directory)
        {
            new ManualScreenshots(directory).Save(
                app.Window, "gui-windows", "metadata-table-window", "A metadata table can stay open in its own window while you work elsewhere.");
        }

        app.SwitchTo("Cupcake");
        app.WaitForDetail(SampleNotebook.Job);
        app.OpenLink(Table);
        app.SwitchTo(Table);
        app.WaitForCell(Organism, 2, "mus musculus");
        Assert.Equal(1, app.CountWindows(Table));
    }

    [Fact]
    public void AnEditShowsInEveryWindow()
    {
        using var app = BrowseTests.OpenSample();
        app.Open(AppSection.Jobs);
        app.OpenRow(SampleNotebook.Job);
        app.Press("OpenWindowButton");
        app.OpenLink(SampleNotebook.Project);
        app.WaitForDetail(SampleNotebook.Project);
        app.SwitchTo(SampleNotebook.Job);
        app.OpenLink(SampleNotebook.Project);
        app.PressEdit("Edit Project");
        app.Enter("nameField", "Renamed");
        app.Submit();
        app.WaitForDetail("Renamed");
        app.SwitchTo("Cupcake");
        app.WaitForDetail("Renamed");
    }

    [Fact]
    public void AStepIsUsedInItsOwnWindow()
    {
        const string Title = $"Step 2 - {SampleNotebook.Session}";
        using var app = BrowseTests.OpenSample();
        app.Open(AppSection.Sessions);
        app.OpenRow(SampleNotebook.Session);
        app.PressNamed("OpenStepButton", "Open Step in New Window, step 2");
        app.SwitchTo(Title);
        app.WaitForDetail(Title);
        app.PressEdit("Start Timer, step 2");
        app.PressEdit("Stop Timer, step 2");
        app.PressEdit("Mark Done, step 2");
        app.WaitForText("Step done");
        app.PressEdit("Add Note, step 2");
        app.Enter("bodyField", "Kept on ice.");
        app.Submit();
        app.WaitForText("Kept on ice.");
        if (Environment.GetEnvironmentVariable(ManualScreenshots.DirectoryVariable) is { Length: > 0 } directory)
        {
            new ManualScreenshots(directory).Save(
                app.Window, "gui-windows", "session-step-window", "A session step can stay open in its own window with its timer and notes.");
        }

        app.SwitchTo("Cupcake");
        app.WaitForText("Step done");
        app.WaitForText("Kept on ice.");
        app.PressNamed("OpenStepButton", "Open Step in New Window, step 2");
        app.SwitchTo(Title);
        Assert.Equal(1, app.CountWindows(Title));

        app.SwitchTo("Cupcake");
        app.Open(AppSection.Settings);
        app.Press("LeaveNotebookButton");
        app.WaitForNoWindow(Title);
    }

    [Fact]
    public void AProtocolStepIsEditedInItsOwnWindow()
    {
        const string Title = $"Step 1 - {SampleNotebook.Protocol}";
        using var app = BrowseTests.OpenSample();
        app.Open(AppSection.Protocols);
        app.OpenRow(SampleNotebook.Protocol);
        app.PressNamed("OpenStepButton", "Open Step in New Window, step 1");
        app.SwitchTo(Title);
        app.WaitForDetail(Title);
        app.PressEdit("Edit Step, step 1");
        app.Type("RichText", "Gently: ");
        app.Submit();
        app.WaitForTextStarting("Gently: ");
        app.SwitchTo("Cupcake");
        app.WaitForTextStarting("Gently: ");
    }

    [Fact]
    public void WindowsFollowLinksAndCloseWithTheNotebook()
    {
        using var app = BrowseTests.OpenSample();
        app.Open(AppSection.Protocols);
        app.OpenRow(SampleNotebook.Protocol);
        app.Press("OpenWindowButton");
        app.SwitchTo(SampleNotebook.Protocol);
        app.WaitForDetail(SampleNotebook.Protocol);

        app.SwitchTo("Cupcake");
        app.Open(AppSection.Sessions);
        app.OpenRow(SampleNotebook.Session);
        app.Press("OpenWindowButton");
        app.SwitchTo(SampleNotebook.Session);
        app.WaitForDetail(SampleNotebook.Session);

        app.SwitchTo("Cupcake");
        app.Open(AppSection.Jobs);
        app.OpenRow(SampleNotebook.Job);
        app.Press("OpenWindowButton");
        app.SwitchTo(SampleNotebook.Job);
        app.OpenLink(Table);
        app.SwitchTo(Table);
        app.WaitForDetail(Table);
        app.SwitchTo(SampleNotebook.Job);
        app.WaitForDetail(SampleNotebook.Job);

        app.SwitchTo("Cupcake");
        app.Open(AppSection.Settings);
        app.Press("LeaveNotebookButton");
        app.WaitForNoWindow(SampleNotebook.Protocol);
        app.WaitForNoWindow(SampleNotebook.Session);
        app.WaitForNoWindow(SampleNotebook.Job);
        app.WaitForNoWindow(Table);
        app.WaitFor("ContinueOfflineButton");
    }
}

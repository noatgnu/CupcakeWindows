using Cupcake.Core.Navigation;
using Xunit;

namespace Cupcake.App.UITests;

[Collection("Cupcake app")]
public sealed class EditSessionTests
{
    private const string FirstStep = "step 1";
    private const string SecondStep = "step 2";

    [Fact]
    public void ASessionIsStartedRenamedAndDeleted()
    {
        using var app = BrowseTests.OpenSample();
        app.Open(AppSection.Sessions);

        app.PressEdit("New Session");
        app.WaitFor("EditDialog");
        app.Press("PrimaryButton");
        app.WaitForText("Session name is needed.");
        app.Enter("nameField", "Repeat run");
        app.SelectOption(SampleNotebook.Protocol);
        app.Submit();
        app.WaitForDetail("Repeat run");
        app.WaitForRows("Repeat run", SampleNotebook.Session);
        app.WaitForText("Local only");
        app.WaitForText("Lysis (30m)");

        app.ChooseEdit("Edit Session");
        app.Enter("nameField", "Repeat run 2");
        app.Submit();
        app.WaitForDetail("Repeat run 2");
        app.ChooseEdit("Delete Session");
        app.Submit();
        app.WaitForRows(SampleNotebook.Session);
    }

    [Fact]
    public void StepsAreTimedMarkedDoneAndNoted()
    {
        using var app = BrowseTests.OpenSample();
        app.Open(AppSection.Sessions);
        app.OpenRow(SampleNotebook.Session);

        app.PressEdit($"Mark Done, {FirstStep}");
        app.WaitForText("Step done");
        app.PressEdit($"Add Note, {FirstStep}");
        app.Enter("bodyField", "Cleared after spinning.");
        app.Submit();
        app.WaitForText("Cleared after spinning.");
        app.PressEdit($"Start Timer, {SecondStep}");
        app.PressEdit($"Stop Timer, {SecondStep}");
        app.ChooseEdit("Reset Timer", SecondStep);
        app.Submit();
        app.WaitForText("Timer stopped, 05:00 left");

        app.ChooseEdit("Add Calculation", FirstStep);
        foreach (var key in new[] { "7", "Multiply", "6", "Equals" })
        {
            app.PressKey(key);
        }

        app.Submit();
        app.WaitForText("7 × 6 = 42");
    }

    [Fact]
    public void ASessionTakesSketchesPhotosAndCrossedOutNotes()
    {
        using var app = BrowseTests.OpenSample();
        app.Open(AppSection.Sessions);
        app.OpenRow(SampleNotebook.Session);
        app.Choose("DetailPicker", 1);

        app.ChooseEdit("Add Sketch", "Session Notes");
        app.WaitFor("SketchCanvas");
        app.Draw("SketchCanvas");
        app.Submit();
        app.ChooseEdit("Add Photo", "Session Notes");
        app.Enter("FilePath", Path.Combine(app.OfflinePaths.AttachmentsDirectory, "missing.png"));
        app.Press("PrimaryButton");
        app.WaitForText("Cupcake couldn't copy that file into this notebook.");
        app.Enter("FilePath", Path.Combine(app.OfflinePaths.AttachmentsDirectory, "gel.png"));
        app.Submit();
        app.PressEdit("Add Note, Session Notes");
        app.Enter("bodyField", "Lane 3 is empty.");
        app.Submit();
        app.WaitForText("Lane 3 is empty.");
        app.ChooseEdit("Cross Out", "Note");
        app.Toggle("DetailToggle");
        app.WaitForNoText("Lane 3 is empty.");
    }

    [Fact]
    public void AFinishedTimerIsAnnounced()
    {
        using var app = BrowseTests.OpenSample();
        app.Restart(() => app.ChangeOfflineNotebook(context =>
        {
            context.TimeKeepers.Single().CurrentDuration = 3;
            return Task.CompletedTask;
        }));
        app.Open(AppSection.Sessions);
        app.OpenRow(SampleNotebook.Session);
        app.PressEdit($"Start Timer, {SecondStep}");
        app.Open(AppSection.Jobs);
        app.WaitForText("Timer finished");
    }
}

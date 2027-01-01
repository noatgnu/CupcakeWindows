using Cupcake.Core.Navigation;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Xunit;

namespace Cupcake.App.UITests;

[Collection("Cupcake app")]
public sealed class ManualScreenshotTests
{
    private const string Lineup = "gui-windows";
    private const string ServerVariable = "CUPCAKE_TEST_SERVER";

    [Fact]
    public void CaptureScreens()
    {
        var directory = Environment.GetEnvironmentVariable(ManualScreenshots.DirectoryVariable);
        Assert.SkipWhen(string.IsNullOrEmpty(directory), $"{ManualScreenshots.DirectoryVariable} is not set.");
        var screenshots = new ManualScreenshots(directory!);
        using var app = new CupcakeAppDriver();

        app.WaitFor("SignInButton");
        screenshots.Save(
            app.Window,
            Lineup,
            "sign-in",
            "Sign in with your server's address, username and password, or continue offline.");
        app.ContinueOffline();

        app.Open(AppSection.Sessions);
        app.Open(AppSection.Protocols);
        screenshots.Save(
            app.Window,
            Lineup,
            "navigation",
            "The sidebar opens Protocols, Sessions, Jobs and Inventory, with Notifications and Settings at the bottom.");
    }

    [Fact]
    public void CaptureReadScreens()
    {
        var directory = Environment.GetEnvironmentVariable(ManualScreenshots.DirectoryVariable);
        Assert.SkipWhen(string.IsNullOrEmpty(directory), $"{ManualScreenshots.DirectoryVariable} is not set.");
        var screenshots = new ManualScreenshots(directory!);
        using var app = BrowseTests.OpenSample();

        app.Open(AppSection.Protocols);
        app.OpenRow(SampleNotebook.Protocol);
        app.WaitForText("Lysis (30m)");
        Save("protocols", "A protocol shows its sections and steps, with each step's reagents and amounts filled in.");
        app.PressEdit("Edit Step, step 2");
        app.WaitFor("RichText");
        Save("step-editor", "Steps are written with bold, italic and underlined text, lists, and the names and amounts of the step's reagents.");
        app.Press("CloseButton");
        app.Open(AppSection.Sessions);
        app.OpenRow(SampleNotebook.Session);
        app.WaitForText("Lysate turned slightly cloudy.");
        Save("sessions", "A session shows its protocol's steps with the notes, timers and calculations recorded at each one.");
        app.Choose("DetailPicker", 1);
        app.WaitForText("Used the wrong buffer");
        Save("session-notes", "Session notes include text, photos, recordings and sketches, newest first. Crossed-out notes can be hidden.");
        app.ChooseEdit("Add Sketch", "Session Notes");
        app.Draw("SketchCanvas");
        Save("session-sketch", "Sketches are drawn in the app and saved with the session.");
        app.Submit();
        app.Choose("DetailPicker", 0);
        app.WaitForText("Lysate turned slightly cloudy.");
        app.ChooseEdit("Add Molarity Calculation", "step 1");
        app.Enter("Molarity-concentration", "10");
        app.Enter("Molarity-volume", "100");
        app.Enter("Molarity-molecularWeight", "58.44");
        app.Press("MolarityCalculate");
        Save("molarity-calculator", "The molarity calculator works out the missing value and keeps its working as a note.");
        app.Submit();
        app.WaitForText("Molarity calculator note (1 calculation)");
        app.ChooseEdit("Add Calculation", "step 1");
        app.PressKey("7");
        app.PressKey("Multiply");
        app.PressKey("6");
        app.PressKey("Equals");
        Save("calculator", "Calculations made at a step are saved with it.");
        app.Submit();
        app.Open(AppSection.Jobs);
        app.OpenRow(SampleNotebook.Job);
        app.WaitForText("K-104");
        Save("jobs", "A job shows its project, instrument, funding, metadata table, bookings and notes.");
        app.Open(AppSection.Inventory);
        app.OpenRow(SampleNotebook.Freezer);
        app.OpenRow(SampleNotebook.Shelf);
        app.OpenRow(SampleNotebook.Reagent);
        app.WaitForText("UREA-0012");
        Save("storage", "Storage opens one location at a time. A stored reagent shows its stock, expiry, access and history.");
        app.ChooseEdit("Edit Reagent");
        app.WaitFor("weightField");
        Save("edit-reagent", "A stored reagent's location, barcode, expiration date, notes and photo can be changed.");
        app.Press("CloseButton");
        app.Choose("ViewPicker", 1);
        app.OpenRow(SampleNotebook.Instrument);
        app.WaitForText("Maintenance overdue");
        Save("instruments", "An instrument shows its bookings, metadata, maintenance and support details.");

        void Save(string name, string caption) => screenshots.Save(app.Window, Lineup, name, caption);
    }

    [Fact]
    public void CaptureShareLabel()
    {
        var server = Environment.GetEnvironmentVariable(ServerVariable);
        Assert.SkipWhen(string.IsNullOrEmpty(server), $"{ServerVariable} is not set.");
        Assert.True(new Uri(server!).IsLoopback, "This test signs in, so it only runs against a backend on this computer.");
        using var app = new CupcakeAppDriver();
        app.SignIn(server!, "recorder");
        var freezer = $"Freezer {Guid.NewGuid():N}"[..14];
        app.Open(AppSection.Inventory);
        app.PressEdit("New Location");
        app.Enter("nameField", freezer);
        app.SelectOption("Freezer");
        app.Submit();
        app.OpenRow(freezer);
        app.WaitForFocus("Add Reagent");
        app.ChooseListEdit("Share Link and QR Label");
        app.WaitForText("STORAGE");
        app.Press("CopyLinkButton");
        app.WaitForText("Link copied.");
        app.ChooseItem("ShareCopies", "4");
        app.Press("PrintLabelButton");
        app.CancelPrinting(freezer);
        app.Press("PrintLabelButton");
        app.CancelPrinting(freezer);
        if (Environment.GetEnvironmentVariable(ManualScreenshots.DirectoryVariable) is { Length: > 0 } directory)
        {
            new ManualScreenshots(directory).Save(
                app.Window, Lineup, "qr-label", "Storage, reagents and instruments have a share link and a QR label to print.");
        }

        app.Press("CloseButton");
        app.ChooseListEdit("Delete Location");
        app.Submit();
        app.WaitForText("Storage");
        app.WaitForNoText(freezer);
    }

    [Fact]
    public void CaptureSyncScreens()
    {
        var directory = Environment.GetEnvironmentVariable(ManualScreenshots.DirectoryVariable);
        Assert.SkipWhen(string.IsNullOrEmpty(directory), $"{ManualScreenshots.DirectoryVariable} is not set.");
        var server = Environment.GetEnvironmentVariable(ServerVariable);
        Assert.SkipWhen(string.IsNullOrEmpty(server), $"{ServerVariable} is not set.");
        Assert.True(new Uri(server!).IsLoopback, "This test signs in, so it only runs against a backend on this computer.");
        var screenshots = new ManualScreenshots(directory!);
        using var app = new CupcakeAppDriver();
        app.SignIn(server!, "recorder");
        var account = Assert.Single(app.Instances.Load().Accounts);
        app.Restart(() => app.ChangeNotebook(account, async context =>
        {
            var booking = new CachedInstrumentUsage
            {
                InstrumentServerId = 999999,
                InstrumentName = "Orbitrap",
                TimeStarted = "2027-03-01T09:00:00Z",
                TimeEnded = "2027-03-01T10:00:00Z",
                UsageDescription = "",
                Approved = false,
                Maintenance = false,
            };
            context.Add(booking);
            await context.EnqueueAsync(OutboxOperationType.CreateInstrumentUsage, booking.ClientId);
        }));
        app.Open(AppSection.Settings);
        app.WaitForText("Rejected by server");
        screenshots.Save(
            app.Window,
            Lineup,
            "sync",
            "Settings shows when the notebook last synced and lists changes the server hasn't accepted, with Retry and Discard.");
        app.Press("LeaveNotebookButton");
        app.WaitFor("SignInButton");

        app.Press("ForgetNotebookButton");
        app.WaitForText(account.ForgetQuestion);
        screenshots.Save(
            app.Window,
            Lineup,
            "forget-notebook",
            "Forgetting a notebook deletes its local data and sign-in, and warns first if it has changes that haven't uploaded.");
    }
}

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
        app.Open(AppSection.Sessions);
        app.OpenRow(SampleNotebook.Session);
        app.WaitForText("Lysate turned slightly cloudy.");
        Save("sessions", "A session shows its protocol's steps with the notes, timers and calculations recorded at each one.");
        app.Choose("DetailPicker", 1);
        app.WaitForText("Used the wrong buffer");
        Save("session-notes", "Session notes include text, photos, recordings and sketches, newest first. Crossed-out notes can be hidden.");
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
        app.Choose("ViewPicker", 1);
        app.OpenRow(SampleNotebook.Instrument);
        app.WaitForText("Maintenance overdue");
        Save("instruments", "An instrument shows its bookings, metadata, maintenance and support details.");

        void Save(string name, string caption) => screenshots.Save(app.Window, Lineup, name, caption);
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

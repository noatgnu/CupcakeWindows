using Cupcake.Core.Navigation;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using Xunit;

namespace Cupcake.App.UITests;

[Collection("Cupcake app")]
public sealed class SyncTests
{
    private const string ServerVariable = "CUPCAKE_TEST_SERVER";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    [Fact]
    public void OfflineWorkIsImportedAndSentAfterSigningIn()
    {
        var server = LocalServer();
        using var app = new CupcakeAppDriver();
        app.ContinueOffline();
        app.Restart(() => app.ChangeOfflineNotebook(context =>
        {
            context.Add(new CachedProject { ProjectName = "Made offline" });
            return Task.CompletedTask;
        }));
        app.Open(AppSection.Settings);
        app.Press("LeaveNotebookButton");

        app.SignIn(server, "recorder");
        app.WaitForText("You have 1 item created while offline. Import it to this server now?");
        app.Press("PrimaryButton");

        var account = Assert.Single(app.Instances.Load().Accounts);
        Retry.WhileFalse(() => app.HasSentProject(account, "Made offline"), Timeout, throwOnTimeout: true);
        app.Open(AppSection.Settings);
        app.WaitFor("NoPendingChanges");
    }

    [Fact]
    public void AChangeTheServerRefusesIsShownAndCanBeDiscarded()
    {
        var server = LocalServer();
        using var app = new CupcakeAppDriver();
        app.SignIn(server, "recorder");
        var account = Assert.Single(app.Instances.Load().Accounts);
        app.Restart(() => app.ChangeNotebook(account, async context =>
        {
            var booking = new CachedInstrumentUsage
            {
                InstrumentServerId = 999999,
                InstrumentName = "Sold microscope",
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
        app.WaitForText("Book instrument: Sold microscope");
        app.WaitForText("Rejected by server");
        app.Press("DiscardChangeButton");
        app.WaitForText("The record stays on this device, but this change will not be sent to the server.");
        app.Press("PrimaryButton");

        app.WaitFor("NoPendingChanges");
    }

    [Fact]
    public void WorkingOfflineIsRememberedAndStopsSyncing()
    {
        var server = LocalServer();
        using var app = new CupcakeAppDriver();
        app.SignIn(server, "recorder");
        app.Open(AppSection.Settings);
        app.WaitFor("WorkOfflineSwitch").Patterns.Toggle.Pattern.Toggle();
        Retry.WhileTrue(() => app.WaitFor("SyncNowButton").IsEnabled, Timeout, throwOnTimeout: true);

        app.Restart();
        app.Open(AppSection.Settings);
        Assert.Equal(ToggleState.On, app.WaitFor("WorkOfflineSwitch").Patterns.Toggle.Pattern.ToggleState.Value);
        Assert.False(app.WaitFor("SyncNowButton").IsEnabled);

        app.WaitFor("WorkOfflineSwitch").Patterns.Toggle.Pattern.Toggle();
        Retry.WhileFalse(
            () => app.WaitFor("LastSynced").Name.StartsWith("Last synced at", StringComparison.Ordinal), Timeout, throwOnTimeout: true);
    }

    [Fact]
    public void ForgettingANotebookWarnsAboutUnsyncedChangesAndRemovesIt()
    {
        var server = LocalServer();
        using var app = new CupcakeAppDriver();
        app.SignIn(server, "colleague");
        app.Open(AppSection.Settings);
        app.Press("LeaveNotebookButton");
        app.WaitFor("SignInButton");
        var account = Assert.Single(app.Instances.Load().Accounts);
        app.Restart(() => app.ChangeNotebook(account, context => context.EnqueueAsync(OutboxOperationType.CreateProject, Guid.NewGuid())));

        app.Press("ForgetNotebookButton");
        app.WaitForText(
            "This notebook has unsynced changes that haven't uploaded yet. Forgetting it deletes its local data and sign-in permanently.");
        app.Press("CloseButton");
        Assert.True(app.HasNotebook(account));
        app.Press("ForgetNotebookButton");
        app.WaitForText(account.ForgetQuestion);
        app.Press("PrimaryButton");

        Retry.WhileTrue(() => app.HasNotebook(account) || CredentialLocker.HasToken(account), Timeout, throwOnTimeout: true);
        Retry.WhileTrue(() => app.Instances.Load().Accounts.Any(), Timeout, throwOnTimeout: true);
    }

    internal static string LocalServer()
    {
        var server = Environment.GetEnvironmentVariable(ServerVariable);
        Assert.SkipWhen(string.IsNullOrEmpty(server), $"{ServerVariable} is not set.");
        Assert.True(new Uri(server!).IsLoopback, "This test signs in, so it only runs against a backend on this computer.");
        return server!;
    }
}

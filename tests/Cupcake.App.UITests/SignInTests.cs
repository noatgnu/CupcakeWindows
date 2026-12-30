using Cupcake.Core.Navigation;
using FlaUI.Core.Tools;
using Xunit;

namespace Cupcake.App.UITests;

[Collection("Cupcake app")]
public sealed class SignInTests
{
    private const string ServerVariable = "CUPCAKE_TEST_SERVER";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    [Fact]
    public void RejectsAnInvalidServerUrlAndWarnsAboutHttp()
    {
        using var app = new CupcakeAppDriver();
        Assert.False(app.WaitFor("SignInButton").IsEnabled);
        app.Enter("UsernameField", "someone");
        app.Enter("PasswordField", "secret");

        app.Enter("ServerUrlField", "http://lab.example.org");
        app.WaitFor("UnencryptedWarning");
        app.Enter("ServerUrlField", "ftp://lab.example.org");
        app.Press("SignInButton");

        app.WaitForText("That server URL doesn't look valid.");
    }

    [Fact]
    public void ReopensTheOfflineNotebookAndReportsADamagedOne()
    {
        using var app = new CupcakeAppDriver();
        app.ContinueOffline();
        app.Restart();
        app.WaitFor("SectionTitle");

        app.Restart(app.DamageOfflineNotebook);

        app.WaitForText("Cupcake couldn't open this notebook. Nothing in it was changed or deleted.");
        app.Press("ContinueOfflineButton");
        Assert.True(app.WaitFor("SignInButton").IsOffscreen is false);
    }

    [Fact]
    public void LeavingTheOfflineNotebookIsRemembered()
    {
        using var app = new CupcakeAppDriver();
        app.ContinueOffline();
        app.Open(AppSection.Settings);
        app.Press("LeaveNotebookButton");
        app.WaitFor("SignInButton");

        app.Restart();

        app.WaitFor("SignInButton");
    }

    [Fact]
    public void ReportsASignInThatCannotBeSaved()
    {
        var server = Environment.GetEnvironmentVariable(ServerVariable);
        Assert.SkipWhen(string.IsNullOrEmpty(server), $"{ServerVariable} is not set.");
        Assert.True(new Uri(server!).IsLoopback, "This test signs in, so it only runs against a backend on this computer.");
        using var app = new CupcakeAppDriver();
        app.BlockSavingInstances();
        app.Enter("ServerUrlField", server!);
        app.Enter("UsernameField", "recorder");
        app.Enter("PasswordField", "cupcake-test-password");

        app.Press("SignInButton");

        app.WaitForText("Cupcake couldn't save your sign-in on this computer.");
        Assert.True(app.WaitFor("SignInButton").IsEnabled);
    }

    [Fact]
    public void SignsInStaysSignedInAndSignsOut()
    {
        var server = Environment.GetEnvironmentVariable(ServerVariable);
        Assert.SkipWhen(string.IsNullOrEmpty(server), $"{ServerVariable} is not set.");
        Assert.True(new Uri(server!).IsLoopback, "This test signs in, so it only runs against a backend on this computer.");
        using var app = new CupcakeAppDriver();
        app.Enter("ServerUrlField", server!);
        app.Enter("UsernameField", "recorder");
        app.Enter("PasswordField", "wrong");
        app.Press("SignInButton");
        app.WaitForText("Invalid credentials");

        app.Enter("PasswordField", "cupcake-test-password");
        app.Press("SignInButton");
        app.WaitFor("SectionTitle");
        var account = Assert.Single(app.Instances.Load().Accounts);
        Assert.True(CredentialLocker.HasToken(account));

        app.Restart();
        app.Open(AppSection.Settings);
        Assert.Equal("Rec Order", app.WaitFor("AccountName").Name);

        app.Press("SignOutButton");
        app.WaitFor("SignInButton");
        Retry.WhileTrue(() => CredentialLocker.HasToken(account), Timeout, throwOnTimeout: true);
        app.Restart();
        app.WaitFor("SignInButton");

        app.OpenKnownNotebook(account.Title);
        app.WaitForText("You signed out of this notebook. Enter your password to open it.");
        Assert.Equal("recorder", app.WaitFor("UsernameField").Patterns.Value.Pattern.Value.Value);
        Assert.Null(app.SectionTitle);
    }

    [Fact]
    public void TwoPeopleOnOneServerKeepSeparateNotebooks()
    {
        var server = Environment.GetEnvironmentVariable(ServerVariable);
        Assert.SkipWhen(string.IsNullOrEmpty(server), $"{ServerVariable} is not set.");
        Assert.True(new Uri(server!).IsLoopback, "This test signs in, so it only runs against a backend on this computer.");
        using var app = new CupcakeAppDriver();
        foreach (var username in new[] { "recorder", "colleague" })
        {
            app.Enter("ServerUrlField", server!);
            app.Enter("UsernameField", username);
            app.Enter("PasswordField", "cupcake-test-password");
            app.Press("SignInButton");
            app.WaitFor("SectionTitle");
            app.Open(AppSection.Settings);
            app.Press("LeaveNotebookButton");
            app.WaitFor("SignInButton");
        }

        var accounts = app.Instances.Load().Accounts.ToList();
        Assert.Equal(["recorder", "colleague"], accounts.Select(account => account.User.Username));
        Assert.All(accounts, account => Assert.True(CredentialLocker.HasToken(account)));
        Assert.All(accounts, account => Assert.True(app.HasNotebook(account)));

        app.OpenKnownNotebook(accounts[0].Title);
        app.Open(AppSection.Settings);
        Assert.Equal("Rec Order", app.WaitFor("AccountName").Name);
        app.Press("SignOutButton");
        app.WaitFor("SignInButton");
        Assert.False(CredentialLocker.HasToken(accounts[0]));

        app.OpenKnownNotebook(accounts[1].Title);
        app.Open(AppSection.Settings);
        Assert.Equal($"colleague on {server}", app.WaitFor("AccountDetail").Name);
        app.Press("SignOutButton");
        app.WaitFor("SignInButton");
    }
}

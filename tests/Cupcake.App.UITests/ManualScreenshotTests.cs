using Cupcake.Core.Navigation;
using Xunit;

namespace Cupcake.App.UITests;

[Collection("Cupcake app")]
public sealed class ManualScreenshotTests
{
    private const string Lineup = "gui-windows";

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
}

using Cupcake.Core.Navigation;
using Xunit;

namespace Cupcake.App.UITests;

[Collection("Cupcake app")]
public sealed class WideWindowTests
{
    [Fact]
    public void RecordsFillAWideWindow()
    {
        using var app = BrowseTests.OpenSample();
        app.Resize(1900, 900);

        app.Open(AppSection.Sessions);
        app.OpenRow(SampleNotebook.Session);
        app.WaitForText("Lysate turned slightly cloudy.");
        Capture(app, "wide-session");
        Assert.Equal(app.WaitFor("DetailTitle").BoundingRectangle.Left, app.WaitFor("DetailSection").BoundingRectangle.Left);

        app.Open(AppSection.Jobs);
        app.OpenRow(SampleNotebook.Job);
        app.WaitForText("K-104");
        Capture(app, "wide-job");
        var link = app.WaitFor("DetailLink").BoundingRectangle;
        Assert.Equal(app.WaitFor("DetailTitle").BoundingRectangle.Left, link.Left);
        Assert.InRange(app.Window.BoundingRectangle.Right - link.Right, 0, link.Left - app.WaitFor("RecordList").BoundingRectangle.Right + 80);

        app.Open(AppSection.Protocols);
        app.OpenRow(SampleNotebook.Protocol);
        app.WaitForText("Lysis (30m)");
        Capture(app, "wide-protocol");

        app.Open(AppSection.Inventory);
        app.OpenRow(SampleNotebook.Freezer);
        app.OpenRow(SampleNotebook.Shelf);
        app.OpenRow(SampleNotebook.Reagent);
        app.WaitForText("UREA-0012");
        Capture(app, "wide-reagent");

        app.Open(AppSection.Settings);
        Capture(app, "wide-settings");
    }

    private static void Capture(CupcakeAppDriver app, string name)
    {
        if (Environment.GetEnvironmentVariable(ManualScreenshots.DirectoryVariable) is { Length: > 0 } directory)
        {
            new ManualScreenshots(directory).Save(app.Window, "gui-windows", name, "A record fills a wide window.");
        }
    }
}

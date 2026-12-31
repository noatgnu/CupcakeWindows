using Cupcake.Core.Navigation;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Xunit;

namespace Cupcake.App.UITests;

[Collection("Cupcake app")]
public sealed class BrowseTests
{
    [Fact]
    public void ProtocolsAndSessionsCanBeReadOffline()
    {
        using var app = OpenSample();

        app.Open(AppSection.Protocols);
        app.Enter("SearchField", "digest");
        app.WaitForRows("Tryptic digest");
        app.Enter("SearchField", "");
        app.OpenRow(SampleNotebook.Protocol);
        app.WaitForText("Lysis (30m)");
        app.WaitForText("Urea: 4.8 g");

        app.Open(AppSection.Sessions);
        app.OpenRow(SampleNotebook.Session);
        app.WaitForText("Lysate turned slightly cloudy.");
        app.WaitForText("Timer stopped, 04:05 left");
        app.WaitForText("12 × 0.5 = 6");
        app.Choose("DetailPicker", 1);
        app.WaitForText("Used the wrong buffer");
        app.WaitForPicture("Photo note");
        app.WaitForNoText("Try Again");
        app.Toggle("DetailToggle");
        app.WaitForNoText("Used the wrong buffer");
    }

    [Fact]
    public void JobsLinkToTheirProjectAndInstrument()
    {
        using var app = OpenSample();

        app.Open(AppSection.Jobs);
        app.OpenRow(SampleNotebook.Job);
        app.WaitForText("K-104");
        app.OpenLink(SampleNotebook.Project);
        app.WaitForDetail(SampleNotebook.Project);
        app.Press("BackButton");
        app.WaitForDetail(SampleNotebook.Job);
        app.OpenLink(SampleNotebook.Instrument);
        app.WaitForText("Maintenance overdue");
        app.Press("BackButton");
        app.WaitForDetail(SampleNotebook.Job);

        app.Choose("ViewPicker", 1);
        app.WaitForRows(SampleNotebook.Project);
    }

    [Fact]
    public void StorageOpensLevelByLevelInANarrowWindow()
    {
        using var app = OpenSample();
        app.Resize(560, 700);
        app.WaitForNoText("Inventory");

        app.Open(AppSection.Inventory);
        app.OpenRow(SampleNotebook.Freezer);
        app.WaitForRows(SampleNotebook.Shelf);
        app.OpenRow(SampleNotebook.Shelf);
        app.OpenRow(SampleNotebook.Reagent);
        app.WaitForText("Freezer 2 > Top shelf");
        app.WaitForText("UREA-0012");
        Assert.Null(app.SectionTitle);
        app.Press("BackButton");
        app.WaitForRows(SampleNotebook.Reagent);
        Assert.Equal("Inventory", app.SectionTitle);
    }

    [Fact]
    public void ServerRecordsStayReadableWithoutAConnection()
    {
        var server = SyncTests.LocalServer();
        using var app = new CupcakeAppDriver();
        app.SignIn(server, "colleague");
        var account = Assert.Single(app.Instances.Load().Accounts);
        var name = $"Read offline {Guid.NewGuid():N}";
        app.Restart(() => app.ChangeNotebook(account, async context =>
        {
            var project = new CachedProject { ProjectName = name };
            context.Add(project);
            await context.EnqueueAsync(OutboxOperationType.CreateProject, project.ClientId);
        }));
        app.Open(AppSection.Jobs);
        app.Choose("ViewPicker", 1);
        app.OpenRow(name);
        app.WaitForNoText("Pending sync");

        app.Open(AppSection.Settings);
        app.Toggle("WorkOfflineSwitch");
        app.Restart();
        app.Open(AppSection.Notifications);
        app.WaitForText("The server can't be reached right now.");
        app.Open(AppSection.Jobs);
        app.Choose("ViewPicker", 1);
        app.OpenRow(name);
        app.WaitForDetail(name);
        app.Open(AppSection.Settings);
        app.Toggle("WorkOfflineSwitch");
        app.Open(AppSection.Notifications);
        app.WaitForText("No notifications yet.");
    }

    internal static CupcakeAppDriver OpenSample()
    {
        var app = new CupcakeAppDriver();
        try
        {
            app.ContinueOffline();
            app.Restart(() => app.ChangeOfflineNotebook(context => SampleNotebook.FillAsync(context, app.OfflinePaths)));
            return app;
        }
        catch
        {
            app.Dispose();
            throw;
        }
    }
}

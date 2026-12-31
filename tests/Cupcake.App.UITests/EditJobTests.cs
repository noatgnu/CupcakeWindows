using Cupcake.Core.Navigation;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Cupcake.App.UITests;

[Collection("Cupcake app")]
public sealed class EditJobTests
{
    [Fact]
    public void EveryLineOfADescriptionSurvivesAnEdit()
    {
        const string Description = "First line\nSecond line";
        using var app = BrowseTests.OpenSample();
        app.Restart(() => app.ChangeOfflineNotebook(async context =>
            (await context.Projects.FirstAsync(project => project.ProjectName == SampleNotebook.Project)).ProjectDescription = Description));
        app.Open(AppSection.Jobs);
        app.OpenRow(SampleNotebook.Job);
        app.OpenLink(SampleNotebook.Project);
        app.PressEdit("Edit Project");
        app.Enter("nameField", "Renamed");
        app.Submit();
        app.WaitForDetail("Renamed");
        Assert.Equal(Description, app.ReadOfflineNotebook(context => context.Projects.Single(project => project.ProjectName == "Renamed").ProjectDescription));
    }

    [Fact]
    public void AProjectAndItsJobAreMadeOffline()
    {
        using var app = BrowseTests.OpenSample();
        app.Open(AppSection.Jobs);
        app.Choose("ViewPicker", 1);
        app.PressEdit("New Project");
        app.Press("PrimaryButton");
        app.WaitForText("Project name is needed.");
        app.Enter("nameField", "Rab screen");
        app.Submit();
        app.WaitForDetail("Rab screen");
        app.PressEdit("Edit Project");
        app.Enter("descriptionField", "Second round");
        app.Submit();
        app.WaitForText("Second round");

        app.Choose("ViewPicker", 0);
        app.PressEdit("New Job");
        app.Enter("nameField", "Pilot run");
        app.SelectOption("Rab screen");
        app.Submit();
        app.WaitForDetail("Pilot run");
        app.OpenLink("Rab screen");
        app.WaitForDetail("Rab screen");
        app.Press("BackButton");
        app.WaitForDetail("Pilot run");
        app.PressEdit("Add Note, Notes");
        app.Enter("bodyField", "Pools first");
        app.Submit();
        app.WaitForText("Pools first");

        app.Choose("ViewPicker", 1);
        app.OpenRow("Rab screen");
        app.WaitForDetail("Rab screen");
        app.ChooseEdit("Delete Project");
        app.Submit();
        app.WaitForRows(SampleNotebook.Project);
    }

    [Fact]
    public void AnInstrumentIsBookedOffline()
    {
        using var app = BrowseTests.OpenSample();
        app.Open(AppSection.Inventory);
        app.Choose("ViewPicker", 1);
        app.OpenRow(SampleNotebook.Instrument);
        app.PressEdit("Book, Bookings");
        app.Enter("descriptionField", "Pilot slides");
        app.Submit();
        app.WaitForText("Pilot slides");
    }

    [Fact]
    public void AnInstrumentAndAJobAreManagedOnTheServer()
    {
        var server = Environment.GetEnvironmentVariable("CUPCAKE_TEST_SERVER");
        Assert.SkipWhen(string.IsNullOrEmpty(server), "CUPCAKE_TEST_SERVER is not set.");
        Assert.True(new Uri(server!).IsLoopback, "This test signs in, so it only runs against a backend on this computer.");
        using var app = new CupcakeAppDriver();
        app.SignIn(server!, "recorder");
        var name = $"Confocal {Guid.NewGuid():N}"[..14];
        app.Open(AppSection.Inventory);
        app.Choose("ViewPicker", 1);
        app.PressEdit("New Instrument");
        app.Enter("nameField", name);
        app.Submit();
        app.WaitForDetail(name);

        app.PressEdit("Add Support Details, Support");
        app.Press("PrimaryButton");
        app.WaitForText("Enter a vendor, manufacturer or serial number.");
        app.Enter("vendorField", "Acme Optics");
        app.Submit();
        app.WaitForText("Acme Optics");
        app.ChooseEdit("Add Vendor Contact", "Support");
        app.Enter("nameField", "Kim Doe");
        app.Submit();
        app.WaitForText("Kim Doe");
        app.PressEdit("Log Maintenance, Maintenance");
        app.Enter("descriptionField", "Align laser");
        app.Submit();
        app.OpenLink("Routine");
        app.WaitForDetail("Routine maintenance");
        app.PressEdit("Add Note, Attachments");
        app.Enter("notesField", "Power is up");
        app.Submit();
        app.WaitForText("Power is up");
        app.PressEdit("Mark as Completed");
        app.WaitForText("Completed");
        app.Press("BackButton");
        app.WaitForDetail(name);
        if (Environment.GetEnvironmentVariable(ManualScreenshots.DirectoryVariable) is { Length: > 0 } directory)
        {
            new ManualScreenshots(directory).Save(
                app.Window,
                "gui-windows",
                "manage-instrument",
                "Staff and instrument managers can add support details, contacts, maintenance logs and files, and give people access.");
        }

        app.ChooseEdit("Delete Instrument");
        app.Submit();
        app.WaitForNoText(name);

        app.Open(AppSection.Jobs);
        app.PressEdit("New Job");
        app.Enter("nameField", name);
        app.Submit();
        app.WaitForDetail(name);
        app.PressEdit("Edit Funding, Funding");
        app.EnterText("funderField", "Wellcome");
        app.Submit();
        app.WaitForText("Wellcome");
        app.PressEdit("Submit Job");
        app.Submit();
        app.WaitForText("Submitted");
        app.ChooseEdit("Cancel Job");
        app.Submit();
        app.WaitForText("Cancelled");
    }
}

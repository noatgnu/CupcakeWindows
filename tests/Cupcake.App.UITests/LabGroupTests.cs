using Cupcake.Core.Navigation;
using Xunit;

namespace Cupcake.App.UITests;

[Collection("Cupcake app")]
public sealed class LabGroupTests
{
    [Fact]
    public void AGroupIsMadeAndItsMembersManaged()
    {
        var server = Environment.GetEnvironmentVariable("CUPCAKE_TEST_SERVER");
        Assert.SkipWhen(string.IsNullOrEmpty(server), "CUPCAKE_TEST_SERVER is not set.");
        Assert.True(new Uri(server!).IsLoopback, "This test signs in, so it only runs against a backend on this computer.");
        var name = $"Group {Guid.NewGuid():N}"[..14];
        using var app = new CupcakeAppDriver();
        app.SignIn(server!, "recorder");
        app.Open(AppSection.Jobs);
        app.ChooseListEdit("Lab Groups");
        app.SwitchTo("Lab Groups");
        app.PressEdit("Invitations");
        app.WaitForDetail("Invitations");
        app.Press("BackButton");
        app.WaitForDetail("Lab Groups");
        app.PressEdit("New Lab Group");
        app.EnterText("nameField", name);
        app.Submit();
        app.OpenLink(name);
        app.WaitForDetail(name);
        app.PressEdit("Add Member, Members");
        app.ChoosePerson("peopleSearch", "colleague");
        app.Submit();
        app.WaitForText("colleague");
        app.PressEdit("Invite Member, Members");
        app.EnterText("emailField", "newcomer@example.org");
        app.Submit();
        app.WaitForText("newcomer@example.org");
        if (Environment.GetEnvironmentVariable(ManualScreenshots.DirectoryVariable) is { Length: > 0 } directory)
        {
            new ManualScreenshots(directory).Save(
                app.Window, "gui-windows", "lab-group", "A lab group shows its members and the invitations that are still open.");
        }

        app.PressEdit("Manage Permissions");
        app.WaitForDetail("Manage Permissions");
        app.PressEdit("Change, colleague");
        app.Toggle("viewField");
        app.Toggle("inviteField");
        app.Submit();
        app.WaitForText("View, Invite");
        app.Press("BackButton");
        app.WaitForDetail(name);
        app.ChooseEdit("Remove", "colleague");
        app.Submit();
        app.WaitForNoText("colleague");
        app.ChooseEdit("Cancel Invite", "newcomer@example.org");
        app.Submit();
        app.WaitForNoText("newcomer@example.org");
    }
}

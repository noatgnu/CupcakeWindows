using Cupcake.Core.Navigation;
using Xunit;

namespace Cupcake.App.UITests;

[Collection("Cupcake app")]
public sealed class ColumnTemplateTests
{
    [Fact]
    public void ATemplateIsMadeSharedAndDeleted()
    {
        var server = Environment.GetEnvironmentVariable("CUPCAKE_TEST_SERVER");
        Assert.SkipWhen(string.IsNullOrEmpty(server), "CUPCAKE_TEST_SERVER is not set.");
        Assert.True(new Uri(server!).IsLoopback, "This test signs in, so it only runs against a backend on this computer.");
        var name = $"Cage {Guid.NewGuid():N}"[..14];
        using var app = new CupcakeAppDriver();
        app.SignIn(server!, "recorder");
        app.Open(AppSection.Jobs);
        app.ChooseListEdit("My Column Templates");
        app.SwitchTo("My Column Templates");
        app.PressEdit("New Template");
        app.EnterText("nameField", name);
        app.EnterText("columnNameField", $"characteristics[{name}]");
        app.Submit();
        app.EnterText("DetailSearch", name);
        app.WaitForText("My Templates (1)");
        app.WaitForText($"characteristics[{name}] · Private");
        if (Environment.GetEnvironmentVariable(ManualScreenshots.DirectoryVariable) is { Length: > 0 } directory)
        {
            new ManualScreenshots(directory).Save(
                app.Window, "gui-windows", "column-templates", "My Column Templates lists the templates that new metadata columns are made from.");
        }

        app.ChooseItem("DetailPicker", "Grouped");
        app.OpenLink(name);
        app.WaitForDetail($"characteristics[{name}]");
        app.ChooseEdit("Share", name);
        app.WaitForDetail($"Share “{name}”");
        app.WaitForText("Not shared with anyone yet.");
        app.Press("BackButton");
        app.WaitForDetail($"characteristics[{name}]");
        app.ChooseEdit("Delete", name);
        app.Submit();
        app.WaitForText("No templates for this column.");
        app.Press("BackButton");
        app.WaitForDetail("My Column Templates");
        app.WaitForText("No matching columns found.");
    }
}

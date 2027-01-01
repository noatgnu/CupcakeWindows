using Cupcake.Core.Navigation;
using Cupcake.Core.Networking.Dtos;
using FlaUI.Core.Tools;
using Xunit;

namespace Cupcake.App.UITests;

[Collection("Cupcake app")]
public sealed class MetadataTablesTests
{
    [Fact]
    public async Task ATableIsMadeFoundEditedAndDeleted()
    {
        var server = Environment.GetEnvironmentVariable("CUPCAKE_TEST_SERVER");
        Assert.SkipWhen(string.IsNullOrEmpty(server), "CUPCAKE_TEST_SERVER is not set.");
        Assert.True(new Uri(server!).IsLoopback, "This test signs in, so it only runs against a backend on this computer.");
        var name = $"Tables {Guid.NewGuid():N}"[..15];
        using (var client = await TestServer.SignInAsync(new Uri(server!)))
        {
            await client.PostAsync<CreateMetadataTableTemplateRequest, MetadataTableTemplateDto>(
                "metadata-table-templates/", new CreateMetadataTableTemplateRequest { Name = name });
            for (var number = 1; number <= 26; number++)
            {
                await client.PostAsync<CreateMetadataTableRequest, MetadataTableDto>(
                    "metadata-tables/", new CreateMetadataTableRequest { Name = $"{name} {number}", SampleCount = 2 });
            }
        }

        using var app = new CupcakeAppDriver();
        app.SignIn(server!, "recorder");
        app.Open(AppSection.Settings);
        Retry.WhileFalse(
            () => app.WaitFor("LastSynced").Name.StartsWith("Last synced at", StringComparison.Ordinal), TimeSpan.FromSeconds(30), throwOnTimeout: true);
        app.Open(AppSection.Jobs);
        app.ChooseListEdit("Metadata Tables");
        app.SwitchTo("Metadata Tables");
        app.EnterText("DetailSearch", name);
        app.WaitForText("Tables (26)");
        app.ChooseIn("Page", "26–26 of 26");
        app.WaitForLink($"{name} 1");
        app.PressEdit("New Table from Template");
        app.SelectOption($"{name} (0 columns)");
        app.EnterText("nameField", $"{name} made");
        app.Submit();
        app.SwitchTo($"{name} made");
        app.WaitForDetail($"{name} made");
        app.SwitchTo("Metadata Tables");
        app.WaitForText("Tables (27)");
        app.EnterText("DetailSearch", $"{name} made");
        app.WaitForText("Tables (1)");
        app.PressCheck("DetailToggle", "Search by column content");
        app.EnterText("columnName", "organism");
        app.WaitForText("No metadata tables found.");
        Assert.Equal("organism", app.WaitFor("columnName").Patterns.Value.Pattern.Value.Value);
        app.PressCheck("DetailToggle", "Search by column content");
        app.WaitForText("Tables (1)");
        if (Environment.GetEnvironmentVariable(ManualScreenshots.DirectoryVariable) is { Length: > 0 } directory)
        {
            app.EnterText("DetailSearch", name);
            app.WaitForText("Tables (27)");
            new ManualScreenshots(directory).Save(
                app.Window, "gui-windows", "metadata-tables", "Metadata Tables lists the tables on the server. Each one opens in its own window.");
            app.EnterText("DetailSearch", $"{name} made");
            app.WaitForText("Tables (1)");
        }

        app.ChooseEdit("Edit", $"{name} made");
        app.Toggle("lockedField");
        app.Submit();
        app.WaitForText("Locked");
        app.ChooseEdit("Delete", $"{name} made");
        app.Submit();
        app.WaitForText("No metadata tables found.");
    }
}

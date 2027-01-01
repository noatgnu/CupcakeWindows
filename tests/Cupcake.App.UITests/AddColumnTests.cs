using Cupcake.Core.Navigation;
using Cupcake.Core.Networking.Dtos;
using FlaUI.Core.Tools;
using Xunit;

namespace Cupcake.App.UITests;

[Collection("Cupcake app")]
public sealed class AddColumnTests
{
    [Fact]
    public async Task ANewColumnFollowsTheTablesSchemas()
    {
        var server = Environment.GetEnvironmentVariable("CUPCAKE_TEST_SERVER");
        Assert.SkipWhen(string.IsNullOrEmpty(server), "CUPCAKE_TEST_SERVER is not set.");
        Assert.True(new Uri(server!).IsLoopback, "This test signs in, so it only runs against a backend on this computer.");
        var name = $"Schema {Guid.NewGuid():N}"[..15];
        var (first, second) = ($"characteristics[{name} tissue]", $"characteristics[{name} strain]");
        using (var client = await TestServer.SignInAsync(new Uri(server!)))
        {
            await client.PostAsync<CreateMetadataTableTemplateRequest, MetadataTableTemplateDto>(
                "metadata-table-templates/", new CreateMetadataTableTemplateRequest { Name = name });
            var schemas = await client.GetAsync<IReadOnlyList<ServerSchemaDto>>("metadata-table-templates/available_schemas/", "limit", "100");
            foreach (var schema in schemas.Where(schema => schema.Name is "base" or "human"))
            {
                foreach (var column in new[] { first, second })
                {
                    await client.PostAsync<object, MetadataColumnTemplateDto>(
                        "column-templates/",
                        new { name = column, column_name = column, column_type = "characteristics", schema = schema.Id, source_schema = schema.Name });
                }
            }
        }

        using var app = new CupcakeAppDriver();
        app.SignIn(server!, "recorder");
        app.Open(AppSection.Settings);
        Retry.WhileFalse(
            () => app.WaitFor("LastSynced").Name.StartsWith("Last synced at", StringComparison.Ordinal), TimeSpan.FromSeconds(30), throwOnTimeout: true);
        app.Open(AppSection.Jobs);
        app.PressEdit("New Job");
        app.Enter("nameField", name);
        app.Submit();
        app.WaitForDetail(name);
        app.PressEdit("Create from Template, Metadata Table");
        app.SelectOption($"{name} (personal, 0 columns)");
        app.EnterNumber("samplesField", 2);
        app.Submit();
        app.OpenLink($"{name} - Metadata");
        app.SwitchTo($"{name} - Metadata");
        app.WaitForDetail($"{name} - Metadata");
        app.ChooseItem("DetailPicker", "Grouped");
        app.PressEdit("Add Column, Columns (0)");
        app.EnterText("columnField", first);
        app.ChooseSuggestion(first);
        app.Press("PrimaryButton");
        app.WaitForText($"There is more than one version of \"{first}\".");
        app.SelectOption("human");
        if (Environment.GetEnvironmentVariable(ManualScreenshots.DirectoryVariable) is { Length: > 0 } directory)
        {
            new ManualScreenshots(directory).Save(
                app.Window, "gui-windows", "choose-schema", "A column that exists in several schemas asks which version to add when the table doesn't decide it.");
        }

        app.Submit();
        app.PressEdit("Add Column, Columns (1)");
        app.EnterText("columnField", second);
        app.WaitForSuggestion(second);
        app.MoveFocusTo("schemaField");
        app.MoveFocusTo("columnField");
        app.ChooseSuggestion(second);
        app.Submit();
        app.WaitForText("Columns (2)");
    }
}

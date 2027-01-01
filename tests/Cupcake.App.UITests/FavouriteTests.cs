using Cupcake.Core.Navigation;
using FlaUI.Core.Tools;
using Xunit;

namespace Cupcake.App.UITests;

[Collection("Cupcake app")]
public sealed class FavouriteTests
{
    private const string Column = "characteristics[organism]";

    [Fact]
    public async Task AValueIsSavedPickedAndDeletedAsAFavourite()
    {
        var server = Environment.GetEnvironmentVariable("CUPCAKE_TEST_SERVER");
        Assert.SkipWhen(string.IsNullOrEmpty(server), "CUPCAKE_TEST_SERVER is not set.");
        Assert.True(new Uri(server!).IsLoopback, "This test signs in, so it only runs against a backend on this computer.");
        var name = $"Favourite {Guid.NewGuid():N}"[..18];
        var shown = $"Human {name[10..]}";
        await EditMetadataTests.AddTemplatesAsync(new Uri(server!), name);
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
        app.EnterText("columnField", Column);
        app.ChooseSuggestion(Column);
        app.Submit();

        app.PressEdit($"Edit Value, {Column}");
        app.EnterText("valueField", "");
        app.Press("AddFavourite");
        app.WaitForText("Enter a value first.");
        app.EnterText("valueField", "homo sapiens");
        app.Enter("FavouriteDisplayName", shown);
        app.Press("AddFavourite");
        app.WaitForText("Added homo sapiens to Personal.");
        app.WaitForText(shown);
        app.EnterText("valueField", "mus musculus");
        app.PressFavourite(shown);
        app.WaitForText("Filled in homo sapiens.");
        app.WaitForFieldText("valueField", "homo sapiens");
        if (Environment.GetEnvironmentVariable(ManualScreenshots.DirectoryVariable) is { Length: > 0 } directory)
        {
            new ManualScreenshots(directory).Save(
                app.Window, "gui-windows", "favourite-values", "Values you use often can be saved as favourites and picked when you edit a column.");
        }

        app.Press("ManageFavourites");
        app.SwitchTo("My Favourites");
        app.WaitForText("Value: homo sapiens");
        app.ChooseEdit("Delete", shown);
        app.Submit();
        app.WaitForNoText(shown);
        app.SwitchTo($"{name} - Metadata");
        app.WaitForNoText(shown);
        app.Submit();
        app.WaitForText("homo sapiens · all samples");
    }

    [Fact]
    public void FavouritesOpenFromTheJobsList()
    {
        using var app = BrowseTests.OpenSample();
        app.Open(AppSection.Jobs);
        app.ChooseListEdit("My Favourites");
        app.SwitchTo("My Favourites");
        app.WaitForText("No favourites yet.");
    }
}

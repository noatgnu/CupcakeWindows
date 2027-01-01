using Cupcake.Core.Navigation;
using Cupcake.Core.Networking.Dtos;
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
        app.PressListed("FavouriteList", shown);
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
    public async Task ValuesUsedInTheProjectArePicked()
    {
        var server = Environment.GetEnvironmentVariable("CUPCAKE_TEST_SERVER");
        Assert.SkipWhen(string.IsNullOrEmpty(server), "CUPCAKE_TEST_SERVER is not set.");
        Assert.True(new Uri(server!).IsLoopback, "This test signs in, so it only runs against a backend on this computer.");
        var name = $"History {Guid.NewGuid():N}"[..16];
        await EditMetadataTests.AddTemplatesAsync(new Uri(server!), name);
        using (var client = await TestServer.SignInAsync(new Uri(server!)))
        {
            var project = await client.PostAsync<CreateProjectRequest, ProjectDto>("projects/", new CreateProjectRequest { ProjectName = name });
            var session = await client.PostAsync<CreateSessionRequest, SessionDto>(
                "sessions/", new CreateSessionRequest { Name = name, Enabled = true, Protocols = [], Projects = [project.Id] });
            var note = await client.PostAsync<CreateSessionTextAnnotationRequest, SessionAnnotationDto>(
                "session-annotations/",
                new CreateSessionTextAnnotationRequest
                {
                    Session = session.Id, Order = 0,
                    AnnotationData = new CreateSessionTextAnnotationRequest.TextAnnotationData { Annotation = "Worms", AnnotationType = "text", AutoTranscribe = false },
                });
            await client.PostAsync<AddSessionAnnotationColumnRequest, SessionAnnotationColumnAddedResponse>(
                $"session-annotations/{note.Id}/add_metadata_column/", new AddSessionAnnotationColumnRequest { Name = Column, Value = "caenorhabditis elegans" });
            await client.PostAsync<CreateInstrumentJobRequest, InstrumentJobDto>(
                "instrument-jobs/", new CreateInstrumentJobRequest { JobName = name, Project = project.Id });
        }

        using var app = new CupcakeAppDriver();
        app.SignIn(server!, "recorder");
        app.Open(AppSection.Settings);
        Retry.WhileFalse(
            () => app.WaitFor("LastSynced").Name.StartsWith("Last synced at", StringComparison.Ordinal), TimeSpan.FromSeconds(30), throwOnTimeout: true);
        app.Open(AppSection.Jobs);
        app.OpenRow(name);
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
        app.PressListed("ProjectHistoryValues", "unknown");
        app.WaitForText("Filled in unknown.");
        app.PressListed("ProjectSessionValues", "caenorhabditis elegans");
        app.WaitForFieldText("valueField", "caenorhabditis elegans");
        if (Environment.GetEnvironmentVariable(ManualScreenshots.DirectoryVariable) is { Length: > 0 } directory)
        {
            new ManualScreenshots(directory).Save(
                app.Window, "gui-windows", "project-values", "Values already used in the project and its session notes can be picked when you edit a column.");
        }

        app.Submit();
        app.WaitForText("caenorhabditis elegans · all samples");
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

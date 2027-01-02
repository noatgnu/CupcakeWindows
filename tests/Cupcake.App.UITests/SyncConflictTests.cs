using Cupcake.Core.Navigation;
using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using FlaUI.Core.Tools;
using Xunit;

namespace Cupcake.App.UITests;

[Collection("Cupcake app")]
public sealed class SyncConflictTests
{
    private const string Column = "characteristics[organism]";

    [Fact]
    public async Task AValueChangedInBothPlacesIsKeptOrTakenFromTheServer()
    {
        var address = new Uri(SyncTests.LocalServer());
        var name = $"Conflict {Guid.NewGuid():N}"[..17];
        using var client = await TestServer.SignInAsync(address);
        var table = await client.PostAsync<CreateMetadataTableRequest, MetadataTableDto>(
            "metadata-tables/", new CreateMetadataTableRequest { Name = name, SampleCount = 2 });
        var column = (await client.PostAsync<AddColumnWithAutoReorderRequest, AddColumnWithAutoReorderResponse>(
            $"metadata-tables/{table.Id}/add_column_with_auto_reorder/",
            new AddColumnWithAutoReorderRequest
            {
                ColumnData = new AddColumnDataRequest { Name = Column, Type = "characteristics", Value = "homo sapiens" },
            })).Column.Id;

        using var app = new CupcakeAppDriver();
        app.SignIn(address.AbsoluteUri, "recorder");
        app.Open(AppSection.Settings);
        Retry.WhileFalse(
            () => app.WaitFor("LastSynced").Name.StartsWith("Last synced at", StringComparison.Ordinal), TimeSpan.FromSeconds(30), throwOnTimeout: true);
        app.Open(AppSection.Jobs);
        app.ChooseListEdit("Metadata Tables");
        app.SwitchTo("Metadata Tables");
        app.EnterText("DetailSearch", name);
        app.OpenLink(name);
        app.SwitchTo(name);
        app.ChooseItem("DetailPicker", "Grouped");
        app.WaitForText("homo sapiens · all samples");

        await ChangeBothAsync("mus musculus", "danio rerio");
        if (Environment.GetEnvironmentVariable(ManualScreenshots.DirectoryVariable) is { Length: > 0 } directory)
        {
            app.Resize(1100, 860);
            new ManualScreenshots(directory).Save(
                app.Window, "gui-windows", "sync-conflict",
                "When a value was changed here and on the server, Keep Mine overwrites the server and Use Server drops the local change.");
        }

        app.Press("UseServerButton");
        app.WaitFor("NoPendingChanges");
        app.SwitchTo(name);
        app.WaitForText("danio rerio · all samples");

        await ChangeBothAsync("rattus norvegicus", "bos taurus");
        app.Press("KeepMineButton");
        app.WaitFor("NoPendingChanges");
        app.SwitchTo(name);
        app.WaitForText("rattus norvegicus · all samples");
        var tables = await client.GetAsync<PaginatedResponse<MetadataTableDto>>("metadata-tables/", "search", name);
        Assert.Equal("rattus norvegicus", Assert.Single(Assert.Single(tables.Results).Columns).Value);

        async Task ChangeBothAsync(string mine, string theirs)
        {
            app.SwitchTo("Cupcake");
            app.Open(AppSection.Settings);
            app.Toggle("WorkOfflineSwitch");
            Retry.WhileTrue(() => app.WaitFor("SyncNowButton").IsEnabled, TimeSpan.FromSeconds(15), throwOnTimeout: true);
            app.SwitchTo(name);
            app.PressEdit($"Edit Value, {Column}");
            app.EnterText("valueField", mine);
            app.Submit();
            app.WaitForText($"{mine} · all samples");
            app.WaitForText("Pending sync");
            await client.PostAsync<UpdateColumnValueRequest, UpdateColumnValueResponse>(
                $"metadata-columns/{column}/update_column_value/",
                new UpdateColumnValueRequest { Value = theirs, ValueType = ColumnValueUpdateType.ReplaceAll });
            app.SwitchTo("Cupcake");
            app.Toggle("WorkOfflineSwitch");
            app.WaitForText("Conflict with server");
            app.WaitForText($"{Column} in {name}\nYours: {mine} · all samples\nServer: {theirs} · all samples");
            app.SwitchTo(name);
            app.WaitForText("Not saved on server");
            app.SwitchTo("Cupcake");
        }
    }
}

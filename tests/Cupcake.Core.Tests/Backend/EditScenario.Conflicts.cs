using System.Net.Http.Headers;
using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Cupcake.Core.Tests.Browsing;
using Xunit;

namespace Cupcake.Core.Tests.Backend;

public sealed partial class EditScenario
{
    public static Task RunConflictsAsync(BackendContext backend) => RunAsync(backend, scenario => scenario.ConflictsAsync());

    private async Task ConflictsAsync()
    {
        var login = await backend.Auth.LoginAsync("colleague", BackendContext.Password, backend.CancellationToken);
        var authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        var table = await AsColleagueAsync<CreateMetadataTableRequest, MetadataTableDto>(
            "metadata-tables/", new CreateMetadataTableRequest { Name = "Conflict colleague", SampleCount = 2 });
        var kept = await ColumnAsync("characteristics[organism]");
        var dropped = await ColumnAsync("characteristics[disease]");
        await SignedInAsync(null);
        var link = new RecordLink.MetadataTable(table.Id);
        var choices = new DetailChoices { ["adminView"] = 1, Search = "Conflict" };
        await RecordPage.For(source, new RecordLink.MetadataTables()).RefreshAsync(choices, false, backend.CancellationToken);
        Assert.Equal("Conflict colleague", (await RefreshAsync(link)).Title);

        var offline = new RecordEditor(new BrowseSource(notebook, sync, () => true, new FixedClock(Now)));
        await ChangeBothAsync(kept);
        await ChangeBothAsync(dropped);
        await sync.ReplayOutboxAsync();
        var entries = await sync.Changes.ListAsync(backend.CancellationToken);
        Assert.All(entries, entry => Assert.Equal((OutboxEntryStatus.Conflict, OutboxMessages.MetadataConflict), (entry.Status, entry.LastError)));
        Assert.Equal(["mine", "mine"], await ValuesAsync());

        var compared = await sync.CompareConflictsAsync(isOnline: true);
        Assert.Equal(
            new ConflictComparison("characteristics[organism] in Conflict colleague", "Yours: mine · all samples", "Server: theirs · all samples"),
            compared[entries[0].Id]);
        Assert.Equal("characteristics[disease] in Conflict colleague", compared[entries[1].Id].Column);

        await sync.UseServerAsync(entries[1].Id);
        Assert.Equal(["mine", "theirs"], await ValuesAsync());
        await sync.Changes.KeepMineAsync(entries[0].Id, backend.CancellationToken);
        await sync.ReplayOutboxAsync();
        Assert.Empty(await sync.Changes.ListAsync(backend.CancellationToken));
        await RefreshAsync(link);
        Assert.Equal(["mine", "theirs"], await ValuesAsync());

        async Task ChangeBothAsync(long column)
        {
            var form = await offline.OpenAsync(new RecordEdit.EditColumnValue(column), backend.CancellationToken);
            var values = form.CreateValues();
            values["value"] = "mine";
            await form.SubmitAsync(values, backend.CancellationToken);
            await AsColleagueAsync<UpdateColumnValueRequest, UpdateColumnValueResponse>(
                $"metadata-columns/{column}/update_column_value/",
                new UpdateColumnValueRequest { Value = "theirs", ValueType = ColumnValueUpdateType.ReplaceAll });
        }

        async Task<string?[]> ValuesAsync()
        {
            using var context = notebook.CreateContext();
            return [(await context.MetadataColumns.FindAsync(kept))!.Value, (await context.MetadataColumns.FindAsync(dropped))!.Value];
        }

        async Task<long> ColumnAsync(string name) =>
            (await AsColleagueAsync<AddColumnWithAutoReorderRequest, AddColumnWithAutoReorderResponse>(
                $"metadata-tables/{table.Id}/add_column_with_auto_reorder/",
                new AddColumnWithAutoReorderRequest
                {
                    ColumnData = new AddColumnDataRequest { Name = name, Type = "characteristics", Value = "before" },
                })).Column.Id;

        Task<TResponse> AsColleagueAsync<TRequest, TResponse>(string path, TRequest body) =>
            backend.Client.SendAsync<TRequest, TResponse>(HttpMethod.Post, path, body, null, authorization, backend.CancellationToken);
    }
}

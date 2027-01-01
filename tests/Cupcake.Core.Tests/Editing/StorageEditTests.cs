using System.Net;
using Cupcake.Core.Browsing;
using Cupcake.Core.Browsing.Records;
using Cupcake.Core.Editing;
using Cupcake.Core.Networking;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Tests.Browsing;
using Cupcake.Core.Tests.Sync;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Cupcake.Core.Tests.Editing;

public sealed class StorageEditTests : IDisposable
{
    private readonly SyncHarness harness = new();
    private readonly CachedReagent urea = new() { ServerId = 6, Name = "Urea", Unit = "g" };
    private readonly CachedStoredReagent stored;

    public StorageEditTests()
    {
        stored = new CachedStoredReagent
        {
            ServerId = 9, ReagentName = "Urea", ReagentUnit = "g", ReagentClientId = urea.ClientId, StorageObjectServerId = 2, Quantity = 500,
            CurrentQuantity = 40, ExpirationDate = "2027-05-01", PngBase64 = "AAAA", Shareable = true, AccessUsers = [4],
        };
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private BrowseSource Source => new(harness.Notebook, harness.Sync, () => false, new FixedClock(DateTimeOffset.UnixEpoch));

    private BrowseSource Offline => new(harness.Notebook, null, () => true, new FixedClock(DateTimeOffset.UnixEpoch));

    public void Dispose() => harness.Dispose();

    [Fact]
    public async Task AStoredReagentIsAddedToTheOpenLocation()
    {
        await SaveAllAsync();
        var edit = new RecordEdit.NewStoredReagent(2);
        var form = await new RecordEditor(Source).OpenAsync(edit, Cancellation);
        Assert.Equal("Freezer > Shelf", form.Destination);
        var values = form.CreateValues();
        values["reagent"] = new ReagentName("urea", "g");
        values["quantity"] = 25.0;
        values["expires"] = true;
        Assert.Equal("Choose the expiration date.", form.ProblemWith(values));

        var opened = Assert.IsType<RecordLink.StoredReagent>((await RunAsync(
            Source, edit, ("reagent", new ReagentName("urea", "g")), ("quantity", 25.0), ("expires", true),
            ("expiresOn", new DateOnly(2027, 2, 3)), ("everyone", true), ("barcode", " 0123 "))).Opens);

        var row = await harness.RowAsync<CachedStoredReagent>(opened.ClientId);
        Assert.Equal((25, 25, "2027-02-03", "0123", 6L), (row.Quantity, row.CurrentQuantity, row.ExpirationDate, row.Barcode, row.ReagentServerId));
        Assert.Equal((false, false), (row.Shareable, row.AccessAll));
        Assert.Equal(OutboxOperationType.CreateStoredReagent, Assert.Single(await harness.EntriesAsync()).OperationType);
    }

    [Fact]
    public async Task SeveralEditsWaitAsOneChange()
    {
        await SaveAllAsync();
        await RunAsync(Source, new RecordEdit.EditStoredReagent(stored.ClientId), ("expires", false), ("location", "1"), ("notes", "Dry"));
        await RunAsync(Source, new RecordEdit.EditStoredReagent(stored.ClientId), ("removePhoto", true));
        await RunAsync(
            Source, new RecordEdit.ManageAccess(new RecordLink.StoredReagent(stored.ClientId)), ("groups", new RowList<string>(["7"])));

        var row = await harness.RowAsync<CachedStoredReagent>(stored.ClientId);
        Assert.Equal((1L, "Freezer", null, "Dry", null), (row.StorageObjectServerId, row.StorageObjectName, row.ExpirationDate, row.Notes, row.PngBase64));
        Assert.Equal([7], row.AccessLabGroups);
        Assert.Equal([4], row.AccessUsers);
        Assert.Equal(OutboxOperationType.UpdateStoredReagent, Assert.Single(await harness.EntriesAsync()).OperationType);
    }

    [Theory]
    [InlineData("reserve", 35)]
    [InlineData("add", 45)]
    public async Task AStockChangeCountsAtOnce(string action, double left)
    {
        await SaveAllAsync();
        await RunAsync(Source, new RecordEdit.RecordStock(stored.ClientId), ("action", action), ("quantity", 5.0));
        Assert.Equal(left, (await harness.RowAsync<CachedStoredReagent>(stored.ClientId)).CurrentQuantity);
        Assert.Equal(OutboxOperationType.CreateReagentAction, Assert.Single(await harness.EntriesAsync()).OperationType);
    }

    [Theory]
    [InlineData(HttpStatusCode.NoContent, 0, 0)]
    [InlineData(null, 0, 1)]
    [InlineData(HttpStatusCode.Forbidden, 1, 1)]
    public async Task ADeletedReagentWaitsOnlyWhenTheServerCannotBeReached(HttpStatusCode? answer, int left, int queued)
    {
        await SaveAllAsync();
        await RunAsync(Source, new RecordEdit.RecordStock(stored.ClientId), ("quantity", 5.0));
        if (answer is { } status)
        {
            harness.On("DELETE stored-reagents/9/", "{}", status);
        }
        else
        {
            harness.On("DELETE stored-reagents/9/", (_, _) => SyncHarness.NoConnection());
        }

        var deletion = RunAsync(Source, new RecordEdit.DeleteStoredReagent(stored.ClientId));
        if (answer == HttpStatusCode.Forbidden)
        {
            await Assert.ThrowsAsync<ApiHttpException>(() => deletion);
        }
        else
        {
            Assert.True((await deletion).ClosesRecord);
        }

        Assert.Equal(left, await harness.ReadAsync(context => context.StoredReagents.CountAsync(Cancellation)));
        Assert.Equal(left, await harness.ReadAsync(context => context.ReagentActions.CountAsync(Cancellation)));
        var entries = await harness.EntriesAsync();
        Assert.Equal(queued, entries.Count);
        Assert.All(entries, entry => Assert.Equal(
            answer is null ? OutboxOperationType.DeleteStoredReagent : OutboxOperationType.CreateReagentAction, entry.OperationType));
    }

    [Fact]
    public async Task DeletingALocationNamesAndRemovesWhatIsInside()
    {
        await SaveAllAsync();
        harness.On("DELETE storage-objects/1/", "", HttpStatusCode.NoContent);
        var form = await new RecordEditor(Source).OpenAsync(new RecordEdit.DeleteLocation(1), Cancellation);
        Assert.Contains("1 location and 1 stored reagent inside it are deleted too.", form.Message, StringComparison.Ordinal);

        await form.SubmitAsync(form.CreateValues(), Cancellation);

        Assert.Equal(0, await harness.ReadAsync(async context =>
            await context.StorageObjects.CountAsync(Cancellation) + await context.StoredReagents.CountAsync(Cancellation)));
    }

    [Fact]
    public async Task LocationsOfferChangesOnlyWithAServer()
    {
        await SaveAllAsync();
        var query = new BrowseQuery { Location = 2 };
        Assert.Equal(
            ["Add Reagent", "New Location", "Edit Location", "Manage Access", "Share Link and QR Label", "Delete Location"],
            (await new StorageBrowser(Source).ListAsync(query, Cancellation)).Edits.Select(option => option.Label));
        Assert.Equal(["Add Reagent"], (await new StorageBrowser(Offline).ListAsync(query, Cancellation)).Edits.Select(option => option.Label));
        Assert.Equal(["New Location"], (await new StorageBrowser(Source).ListAsync(new BrowseQuery(), Cancellation)).Edits.Select(option => option.Label));
    }

    [Fact]
    public async Task ShareLinksMatchTheOnesTheWebAndMacAppsUse()
    {
        await SaveAllAsync();
        var form = await new RecordEditor(Source).OpenAsync(new RecordEdit.Share(new RecordLink.StoredReagent(stored.ClientId)), Cancellation);
        var share = Assert.IsType<ShareField>(Assert.Single(form.Fields)).Share;
        Assert.Equal(["https://lab.example.org/#/storage/2?reagentId=9", "cupcake://reagent/9?storage=2"], share.Links.Select(link => link.Id));
        Assert.Equal(("Urea", "Freezer > Shelf · 40 g", "ID #9"), (share.Title, share.Subtitle, share.Footer));
    }

    [Theory]
    [InlineData(1, "Freezer", "", "Freezer · ID #1")]
    [InlineData(2, "Shelf", "Freezer", "Shelf · ID #2")]
    public async Task ALocationLabelSaysWhereItIs(long id, string title, string subtitle, string footer)
    {
        await SaveAllAsync();
        var form = await new RecordEditor(Source).OpenAsync(new RecordEdit.Share(new RecordLink.Location(id)), Cancellation);
        var share = Assert.IsType<ShareField>(Assert.Single(form.Fields)).Share;
        Assert.Equal((title, subtitle, footer), (share.Title, share.Subtitle, share.Footer));
    }

    [Fact]
    public void AQrCodeReadsBackAsItsLink()
    {
        const string Link = "https://cupcake.example/#/storage/2?reagentId=9";
        var modules = QrCode.Create(Link);
        var size = modules.GetLength(0);
        var matrix = new ZXing.Common.BitMatrix(size);
        for (var row = 0; row < size; row++)
        {
            for (var column = 0; column < size; column++)
            {
                matrix[column, row] = modules[row, column];
            }
        }

        Assert.Equal(Link, new ZXing.QrCode.Internal.Decoder().decode(matrix, null).Text);
    }

    private static async Task<EditResult> RunAsync(BrowseSource source, RecordEdit edit, params (string Key, object? Value)[] entries)
    {
        var form = await new RecordEditor(source).OpenAsync(edit, Cancellation);
        var values = form.CreateValues();
        foreach (var (key, value) in entries)
        {
            values[key] = value;
        }

        return await form.SubmitAsync(values, Cancellation);
    }

    private Task SaveAllAsync() => harness.SaveAsync(
        urea,
        stored,
        new CachedStorageObject { ServerId = 1, ObjectType = "freezer", ObjectName = "Freezer" },
        new CachedStorageObject { ServerId = 2, ObjectType = "shelf", ObjectName = "Shelf", StoredAtServerId = 1 },
        new CachedLabGroup { ServerId = 7, Name = "Proteomics", IsMember = true });
}

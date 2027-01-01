using System.Net;
using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Cupcake.Core.Networking;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Tests.Browsing;
using Cupcake.Core.Tests.Sync;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Cupcake.Core.Tests.Editing;

public sealed class FavouriteTests : IDisposable
{
    private const long Me = 3;
    private const string Organism = "characteristics[organism]";
    private const string Created = """{"id": 9, "name": "characteristics[organism]", "type": "characteristics", "value": "homo sapiens", "display_value": "Human", "is_global": false}""";
    private readonly SyncHarness harness = new();
    private bool worksOffline;

    public FavouriteTests()
    {
        Source = new BrowseSource(harness.Notebook, harness.Sync, () => worksOffline, new FixedClock(DateTimeOffset.UnixEpoch));
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private BrowseSource Source { get; }

    public void Dispose() => harness.Dispose();

    [Fact]
    public async Task PickingAFavouriteFillsInItsValueNotItsDisplayName()
    {
        await SaveAsync(Row(1, "homo sapiens", "Human"), Row(2, "mus musculus", null), Row(3, "other user", null, user: 8), Row(4, "other column", null, name: "comment[label]"));
        var field = await FieldAsync(Organism);
        var listed = await ListAsync(FavouriteScope.Personal);
        Assert.Equal(["Human", "mus musculus"], listed.Select(row => row.Label));
        Assert.Equal([new FormOption("value", "homo sapiens")], field.Fill(listed[0].Value));
    }

    [Theory]
    [InlineData("comment[modification parameters]", "NT=Oxidation;MT=Variable", "MT", "Variable", "Oxidation")]
    [InlineData("characteristics[age]", "30Y2M0D", "months", "2", "30 years")]
    public async Task AFavouriteFillsTheFieldsOfAColumnWithParts(string column, string value, string key, string expected, string unfit)
    {
        await SaveAsync();
        var field = await FieldAsync(column);
        Assert.Contains(new FormOption(key, expected), field.Fill(value));
        Assert.Empty(field.Fill(unfit));
    }

    [Fact]
    public async Task WhatTheFieldsSayIsWhatGetsSaved()
    {
        await SaveAsync();
        var (form, field) = await FormAsync("comment[modification parameters]");
        var values = form.CreateValues();
        Assert.Equal("", field.ValueOf(values));
        values["NT"] = "Oxidation";
        values["MT"] = "Variable";
        Assert.Equal("NT=Oxidation;MT=Variable", field.ValueOf(values));
        (form, field) = await FormAsync("characteristics[age]");
        values = form.CreateValues();
        Assert.Equal("", field.ValueOf(values));
        values["years"] = 30.0;
        Assert.Equal("30Y0M0D", field.ValueOf(values));
        values["years"] = 30.5;
        Assert.Equal("", field.ValueOf(values));
    }

    [Theory]
    [InlineData(FavouriteScope.Personal, "\"user\":3", "\"lab_group\":5")]
    [InlineData(FavouriteScope.LabGroup, "\"lab_group\":5", "\"user\":3")]
    [InlineData(FavouriteScope.Global, "\"is_global\":true", "\"user\":3")]
    public async Task AddingSendsTheScopeAtOnce(FavouriteScope scope, string sent, string unsent)
    {
        await SaveAsync();
        harness.On("POST favourite-options/", Created);
        var changes = 0;
        Source.Favourites.Changed += () => changes++;
        await (await FieldAsync(Organism)).AddAsync(scope, 5, "homo sapiens", " Human ", Cancellation);
        var request = Assert.Single(harness.Requests, request => request.Route == "POST favourite-options/");
        Assert.Contains(sent, request.Body.Replace(": ", ":"), StringComparison.Ordinal);
        Assert.DoesNotContain(unsent, request.Body.Replace(": ", ":"), StringComparison.Ordinal);
        Assert.Contains("\"Human\"", request.Body, StringComparison.Ordinal);
        Assert.Equal(1, changes);
        Assert.Empty(await harness.EntriesAsync());
        Assert.Equal(9, (await RowsAsync()).Single().ServerId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFavouriteAddedWithoutAConnectionIsSentLaterAsTheSameRequest(bool choseOffline)
    {
        await SaveAsync();
        worksOffline = choseOffline;
        harness.On("POST favourite-options/", (_, _) => SyncHarness.NoConnection());
        await (await FieldAsync(Organism)).AddAsync(FavouriteScope.Personal, null, "homo sapiens", "Human", Cancellation);
        Assert.Equal("Human", Assert.Single(await ListAsync(FavouriteScope.Personal)).Label);
        Assert.Single(await harness.EntriesAsync());
        harness.On("POST favourite-options/", Created);
        await harness.Sync.ReplayOutboxAsync();
        Assert.Empty(await harness.EntriesAsync());
        Assert.Equal(9, (await RowsAsync()).Single().ServerId);
        Assert.Single(harness.Requests.Where(request => request.Route == "POST favourite-options/").Select(request => request.IdempotencyKey).Distinct());
    }

    [Fact]
    public async Task ARefusedFavouriteIsNotKept()
    {
        await SaveAsync();
        harness.On("POST favourite-options/", """{"detail": "Only staff can manage global favourites."}""", HttpStatusCode.Forbidden);
        var field = await FieldAsync(Organism);
        await Assert.ThrowsAsync<ApiHttpException>(() => field.AddAsync(FavouriteScope.Global, null, "homo sapiens", "", Cancellation));
        Assert.Empty(await RowsAsync());
        Assert.Empty(await harness.EntriesAsync());
    }

    [Fact]
    public async Task ARefusedDeleteKeepsTheFavourite()
    {
        var row = Row(1, "homo sapiens", "Human");
        await SaveAsync(row);
        harness.On("DELETE favourite-options/1/", """{"detail": "Only staff can manage global favourites."}""", HttpStatusCode.Forbidden);
        await Assert.ThrowsAsync<ApiHttpException>(() => DeleteAsync(row));
        Assert.Single(await ListAsync(FavouriteScope.Personal));
        Assert.Empty(await harness.EntriesAsync());
        harness.On("DELETE favourite-options/1/", """{"detail": "Not found."}""", HttpStatusCode.NotFound);
        await DeleteAsync(row);
        Assert.Empty(await RowsAsync());
    }

    [Fact]
    public async Task ADeleteWithoutAConnectionWaitsAndCanBeTakenBack()
    {
        var row = Row(1, "homo sapiens", null);
        await SaveAsync(row);
        harness.On("DELETE favourite-options/1/", (_, _) => SyncHarness.NoConnection());
        await DeleteAsync(row);
        Assert.Empty(await ListAsync(FavouriteScope.Personal));
        await harness.Sync.Changes.DiscardAsync(Assert.Single(await harness.EntriesAsync()).Id, Cancellation);
        Assert.Single(await ListAsync(FavouriteScope.Personal));
        await DeleteAsync(row);
        harness.On("DELETE favourite-options/1/", (_, _) => new HttpResponseMessage(HttpStatusCode.NoContent));
        await harness.Sync.ReplayOutboxAsync();
        Assert.Empty(await RowsAsync());
        Assert.Empty(await harness.EntriesAsync());
    }

    [Fact]
    public async Task AnUnsentFavouriteIsDeletedWithItsQueuedChange()
    {
        await SaveAsync();
        worksOffline = true;
        await (await FieldAsync(Organism)).AddAsync(FavouriteScope.Personal, null, "homo sapiens", "", Cancellation);
        await DeleteAsync((await RowsAsync()).Single());
        Assert.Empty(await RowsAsync());
        Assert.Empty(await harness.EntriesAsync());
        Assert.DoesNotContain(harness.Requests, request => request.Route.Contains("favourite-options", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ThePageListsEachScope()
    {
        await SaveAsync();
        var page = (await PageAsync());
        Assert.Equal("No favourites yet.", Assert.Single(page.Sections).EmptyMessage);
        await harness.SaveAsync(
            Row(1, "homo sapiens", "Human"),
            new CachedFavouriteMetadataOption { ServerId = 2, Name = Organism, Type = "characteristics", Value = "rat", LabGroupId = 5, LabGroupName = "Proteomics" },
            new CachedFavouriteMetadataOption { ServerId = 4, Name = Organism, Type = "characteristics", Value = "yeast", IsGlobal = true });
        page = await PageAsync();
        Assert.Equal(["Personal (1)", "Lab Group (1)", "Global (1)"], page.Sections.Select(section => section.Title));
        var entries = page.Sections.SelectMany(section => section.Items).Cast<EntryItem>().ToList();
        Assert.Equal([$"{Organism}", $"{Organism} · Proteomics", $"{Organism}"], entries.Select(entry => entry.Detail));
        Assert.Equal(["Value: homo sapiens", "", ""], entries.Select(entry => entry.Text));
    }

    private static CachedFavouriteMetadataOption Row(long id, string value, string? shown, long user = Me, string name = Organism) => new()
    {
        ServerId = id, Name = name, Type = "characteristics", Value = value, DisplayValue = shown, UserId = user,
    };

    private async Task<DetailPage> PageAsync() =>
        (await RecordPage.For(Source, new RecordLink.Favourites()).LoadAsync([], Cancellation))!;

    private Task<IReadOnlyList<Favourite>> ListAsync(FavouriteScope scope) => Source.Favourites.ListAsync(scope, null, Organism, Cancellation);

    private Task<List<CachedFavouriteMetadataOption>> RowsAsync() =>
        harness.ReadAsync(context => context.FavouriteMetadataOptions.ToListAsync(Cancellation));

    private async Task DeleteAsync(CachedFavouriteMetadataOption row)
    {
        var form = await new RecordEditor(Source).OpenAsync(new RecordEdit.DeleteFavourite(row.ClientId), Cancellation);
        await form.SubmitAsync(form.CreateValues(), Cancellation);
    }

    private async Task<FavouritesField> FieldAsync(string column) => (await FormAsync(column)).Field;

    private async Task<(EditForm Form, FavouritesField Field)> FormAsync(string column)
    {
        var id = await harness.ReadAsync(context => context.MetadataColumns.Where(row => row.Name == column).Select(row => row.ServerId).SingleAsync(Cancellation));
        var form = await new RecordEditor(Source).OpenAsync(new RecordEdit.EditColumnValue(id), Cancellation);
        return (form, Assert.Single(form.Fields.OfType<FavouritesField>()));
    }

    private Task SaveAsync(params object[] rows) => harness.SaveAsync(
    [
        new InstanceMetadata { CurrentUserId = Me },
        new CachedLabGroup { ServerId = 5, Name = "Proteomics", IsMember = true },
        new CachedMetadataTable { ServerId = 2, Name = "Slides", SampleCount = 4, CanEdit = true },
        Column(11, Organism),
        Column(12, "comment[modification parameters]"),
        Column(13, "characteristics[age]"),
        .. rows,
    ]);

    private static CachedMetadataColumn Column(long id, string name) => new()
    {
        ServerId = id, MetadataTableServerId = 2, Name = name, Type = name[..name.IndexOf('[')], Value = "",
    };
}

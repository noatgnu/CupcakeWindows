using System.Net;
using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Cupcake.Core.Tests.Networking;
using Cupcake.Core.Tests.Sync;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Cupcake.Core.Tests.Browsing;

public sealed class MetadataTablesPageTests : IDisposable
{
    private const string List = "GET metadata-tables/";
    private readonly SyncHarness harness = new();
    private readonly List<string> queries = [];
    private int count = 1;
    private bool worksOffline;

    public MetadataTablesPageTests()
    {
        Source = new BrowseSource(harness.Notebook, harness.Sync, () => worksOffline, new FixedClock(DateTimeOffset.UnixEpoch));
        harness.On(List, (request, _) =>
        {
            var query = Uri.UnescapeDataString(request.RequestUri!.Query);
            queries.Add(query);
            var offset = query.Split("offset=") is [_, var start] ? int.Parse(start, System.Globalization.CultureInfo.InvariantCulture) : 0;
            return StubHandler.Json($$"""{"count": {{count}}, "next": null, "results": [{{(offset < count ? Table(offset + 1, "Worms") : "")}}]}""");
        });
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private BrowseSource Source { get; }

    public void Dispose() => harness.Dispose();

    [Fact]
    public async Task TablesAreListedWithWhatTheServerAllows()
    {
        harness.On(List, SyncHarness.Page(Table(1, "Worms", isLocked: true), Table(2, "Flies", canEdit: false)));
        var page = await OpenAsync([]);
        var rows = (await LoadAsync(page, [])).Sections[0].Items.Cast<LinkItem>().ToList();
        Assert.Equal(new RecordLink.MetadataTable(1), rows[0].Link);
        Assert.True(rows[0].Link.OnlyHasOwnWindow);
        Assert.Equal("1 column · 1-2 · colleague", rows[0].Detail);
        Assert.Equal(["Locked"], rows[0].Badges.Select(badge => badge.Text));
        Assert.Equal(["Edit", "Delete"], rows[0].Edits.Select(option => option.Label));
        Assert.Empty(rows[1].Edits);
    }

    [Theory]
    [InlineData(null, "Edit, Delete")]
    [InlineData(true, "Edit, Delete")]
    [InlineData(false, "Edit")]
    public async Task DeleteFollowsTheServerWhenItSaysWhoCanDelete(bool? canDelete, string offered)
    {
        harness.On(List, SyncHarness.Page(Table(1, "Worms", canDelete: canDelete)));
        var page = await OpenAsync([]);
        var row = Assert.Single((await LoadAsync(page, [])).Sections[0].Items);
        Assert.Equal(offered, string.Join(", ", row.Edits.Select(option => option.Label)));
    }

    [Fact]
    public async Task EveryFilterIsSentAndNothingIsAskedTwice()
    {
        await harness.SaveAsync(
            new InstanceMetadata { CurrentUserId = 1, IsStaff = true }, new CachedLabGroup { ServerId = 5, Name = "Proteomics", IsMember = true });
        var choices = new DetailChoices();
        var page = await OpenAsync(choices);
        await LoadAsync(page, choices);
        Assert.Equal(["?limit=25"], queries);

        choices.Search = " worm ";
        choices["labGroup"] = choices["shared"] = choices["adminView"] = choices["byColumn"] = choices["exact"] = 1;
        choices.Texts["columnName"] = "organism ";
        choices.Texts["columnValue"] = "elegans";
        choices.Texts["columnType"] = "characteristics";
        var shown = await LoadAsync(page, choices);
        await page.RefreshAsync(choices, false, Cancellation);
        Assert.Equal(
            "?limit=25&search=worm&lab_group_id=5&show_shared=true&admin_view=true&column_name=organism&column_value=elegans&column_type=characteristics&column_match=exact",
            Assert.Single(queries.Skip(1)));
        Assert.Equal(3, shown.Choices.Count(choice => choice.IsText));

        choices["byColumn"] = 0;
        shown = await LoadAsync(page, choices);
        Assert.Equal("?limit=25&search=worm&lab_group_id=5&show_shared=true&admin_view=true", queries[^1]);
        Assert.DoesNotContain(shown.Choices, choice => choice.IsText);
    }

    [Fact]
    public async Task OnlyStaffAreOfferedEveryTable()
    {
        await harness.SaveAsync(new InstanceMetadata { CurrentUserId = 1 });
        var choices = new DetailChoices { ["adminView"] = 1 };
        var page = await OpenAsync(choices);
        Assert.DoesNotContain((await LoadAsync(page, choices)).Choices, choice => choice.Key == "adminView");
        Assert.Equal(["?limit=25"], queries);
    }

    [Fact]
    public async Task PagesStartOverWhenAFilterChangesAndNeverEndEmpty()
    {
        count = 60;
        var choices = new DetailChoices();
        var page = await OpenAsync(choices);
        var picker = (await LoadAsync(page, choices)).Choices.Single(choice => choice.Key == "page");
        Assert.Equal(["1–25 of 60", "26–50 of 60", "51–60 of 60"], picker.Options);

        choices["page"] = 2;
        Assert.Equal(2, (await LoadAsync(page, choices)).Choices.Single(choice => choice.Key == "page").Selected);
        Assert.Equal("?limit=25&offset=50", queries[^1]);

        count = 30;
        await page.RefreshAsync(choices, true, Cancellation);
        var shown = await LoadAsync(page, choices);
        Assert.Equal("?limit=25&offset=25", queries[^1]);
        Assert.Equal(1, shown.Choices.Single(choice => choice.Key == "page").Selected);
        Assert.Single(shown.Sections[0].Items);

        choices["shared"] = 1;
        Assert.Equal(0, (await LoadAsync(page, choices)).Choices.Single(choice => choice.Key == "page").Selected);
        Assert.Equal("?limit=25&show_shared=true", queries[^1]);
        Assert.Equal(0, choices["page"]);
    }

    [Fact]
    public async Task AProblemIsShownInsteadOfAnEmptyList()
    {
        harness.On(List, """{"detail": "Busy."}""", HttpStatusCode.ServiceUnavailable);
        var page = RecordPage.For(Source, new RecordLink.MetadataTables());
        Assert.Equal("Loading tables…", (await LoadAsync(page, [])).Sections[0].EmptyMessage);
        await Assert.ThrowsAnyAsync<Cupcake.Core.Networking.ApiException>(() => page.RefreshAsync([], false, Cancellation));
        Assert.DoesNotContain("No metadata tables", (await LoadAsync(page, [])).Sections[0].EmptyMessage, StringComparison.Ordinal);
        worksOffline = true;
        Assert.Contains(
            "can reach the server",
            (await LoadAsync(RecordPage.For(Source, new RecordLink.MetadataTables()), [])).Sections[0].EmptyMessage,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task ATableTheServerOnlyListsIsReadFromTheList()
    {
        var page = await OpenAsync(new DetailChoices { ["shared"] = 1 });
        Assert.NotNull(page);
        var table = RecordPage.For(Source, new RecordLink.MetadataTable(1));
        await table.RefreshAsync([], false, Cancellation);
        Assert.Equal("Worms", (await table.LoadAsync([], Cancellation))!.Title);
        Assert.Contains("search=Worms&show_shared=true", queries[^1], StringComparison.Ordinal);
        await Assert.ThrowsAnyAsync<Cupcake.Core.Networking.ApiException>(
            () => RecordPage.For(Source, new RecordLink.MetadataTable(9)).RefreshAsync([], false, Cancellation));
    }

    [Fact]
    public async Task ATableIsMadeFromATemplateAndOpened()
    {
        await harness.SaveAsync(new CachedMetadataTableTemplate { ServerId = 3, Name = "Digest", ColumnCount = 2 });
        harness.On("POST metadata-table-templates/create_table_from_template/", Table(8, "New"));
        var page = await OpenAsync([]);
        var form = await new RecordEditor(Source).OpenAsync(new RecordEdit.NewMetadataTable(), Cancellation);
        var values = form.CreateValues();
        (values["template"], values["name"], values["samples"]) = ("3", "New", 0.0);
        Assert.NotNull(form.ProblemWith(values));
        values["samples"] = 4.0;
        var result = await form.SubmitAsync(values, Cancellation);
        Assert.Equal(new RecordLink.MetadataTable(8), result.Opens);
        Assert.Equal("""{"name":"New","template_id":3,"sample_count":4}""", harness.Requests[^1].Body);
        await LoadAsync(page, []);
        Assert.Equal(2, queries.Count);
    }

    [Fact]
    public async Task ADeletedTableLeavesTheListAndThisComputer()
    {
        harness.On("DELETE metadata-tables/1/", (_, _) => new HttpResponseMessage(HttpStatusCode.NoContent));
        await harness.SaveAsync(
            new CachedMetadataTable { ServerId = 1, Name = "Worms" }, new CachedMetadataColumn { ServerId = 4, MetadataTableServerId = 1, Name = "a", Type = "b" });
        var page = await OpenAsync([]);
        count = 0;
        var form = await new RecordEditor(Source).OpenAsync(new RecordEdit.DeleteMetadataTable(1, "Worms"), Cancellation);
        Assert.True(form.IsDestructive);
        await form.SubmitAsync(form.CreateValues(), Cancellation);
        Assert.Equal("No metadata tables found.", (await LoadAsync(page, [])).Sections[0].EmptyMessage);
        Assert.False(await harness.ReadAsync(context => context.MetadataTables.AnyAsync(Cancellation)));
        Assert.False(await harness.ReadAsync(context => context.MetadataColumns.AnyAsync(Cancellation)));
    }

    [Fact]
    public async Task AListedTableThatChangesOnTheServerIsReadAgain()
    {
        var page = await OpenAsync([]);
        Assert.False(await page.FollowAsync(new LiveEvent.TableChanged(7), Cancellation));
        Assert.True(await page.FollowAsync(new LiveEvent.TableChanged(1), Cancellation));
        await LoadAsync(page, []);
        Assert.Equal(2, queries.Count);
    }

    private static async Task<DetailPage> LoadAsync(RecordPage page, DetailChoices choices) => (await page.LoadAsync(choices, Cancellation))!;

    private static string Table(long id, string name, bool canEdit = true, bool isLocked = false, bool? canDelete = null) => $$"""
        {"id": {{id}}, "name": "{{name}}", "description": null, "sample_count": 2, "version": "1.0", "owner_username": "colleague", "column_count": 1,
         "sample_range": "1-2", "is_published": false, "is_locked": {{(isLocked ? "true" : "false")}}, "can_edit": {{(canEdit ? "true" : "false")}}, "columns": []{{(canDelete is { } value ? $", \"can_delete\": {(value ? "true" : "false")}" : "")}}}
        """;

    private async Task<RecordPage> OpenAsync(DetailChoices choices)
    {
        var page = RecordPage.For(Source, new RecordLink.MetadataTables());
        await page.RefreshAsync(choices, false, Cancellation);
        return page;
    }
}

using System.Net;
using Cupcake.Core.Browsing;
using Cupcake.Core.Browsing.Records;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Tests.Sync;
using Xunit;

namespace Cupcake.Core.Tests.Browsing;

public sealed class BrowserTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2027, 3, 10, 12, 0, 0, TimeSpan.Zero);
    private readonly SyncHarness harness = new();
    private readonly BrowseSource source;

    public BrowserTests()
    {
        source = new BrowseSource(harness.Notebook, harness.Sync, () => false, new FixedClock(Now));
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose() => harness.Dispose();

    [Fact]
    public async Task ProtocolsAreNewestFirstWithoutMissingOnes()
    {
        await SignedInAsync();
        await harness.SaveAsync(
            new CachedProtocol { ProtocolTitle = "Old lysis", Enabled = true, ServerId = 1, OwnerServerId = 7, CreatedAt = Now.AddDays(-2) },
            new CachedProtocol { ProtocolTitle = "Digest", Enabled = true, ServerId = 2, OwnerServerId = 8, EditorServerIds = [7], CreatedAt = Now },
            new CachedProtocol { ProtocolTitle = "New LYSIS", Enabled = true, CreatedAt = Now.AddDays(-1) },
            new CachedProtocol { ProtocolTitle = "Gone lysis", Enabled = true, ServerId = 3, MissingSince = Now });
        var browser = new ProtocolBrowser(source);

        Assert.Equal(["Digest: Editor", "New LYSIS: Pending sync", "Old lysis: "], await ListAsync(browser, new BrowseQuery()));
        Assert.Equal(["New LYSIS: Pending sync", "Old lysis: "], await ListAsync(browser, new BrowseQuery { Search = " lysis " }));
    }

    [Fact]
    public async Task ServerFiltersKeepTheirLastAnswerWithoutAConnection()
    {
        await harness.SaveAsync(
            new CachedProtocol { ProtocolTitle = "A", Enabled = true, ServerId = 1 },
            new CachedProtocol { ProtocolTitle = "B", Enabled = true, ServerId = 2 });
        harness.On("GET protocols/public_protocols/", """[{"id": 2, "protocol_title": "B", "enabled": true}]""")
            .On("GET protocols/vaulted_protocols/", (_, _) => SyncHarness.NoConnection());
        var browser = new ProtocolBrowser(source);

        Assert.Equal(["B: "], await ListAsync(browser, new BrowseQuery { Filters = [3] }));
        harness.On("GET protocols/public_protocols/", (_, _) => SyncHarness.NoConnection());
        var again = await browser.ListAsync(new BrowseQuery { Filters = [3], Refetches = true }, Cancellation);
        Assert.Single(again.Rows);
        Assert.NotEmpty(again.Notice);
        var never = await browser.ListAsync(new BrowseQuery { Filters = [4] }, Cancellation);
        Assert.Empty(never.Rows);
        Assert.NotEmpty(never.Notice);
    }

    [Fact]
    public async Task SessionsShowTheirProtocolsAndWhoseTheyAre()
    {
        await SignedInAsync();
        var protocol = new CachedProtocol { ProtocolTitle = "Lysis", Enabled = true, ServerId = 1, MissingSince = Now };
        await harness.SaveAsync(
            protocol,
            new CachedSession
            {
                Name = "Mine", Enabled = true, Status = "in_progress", ServerId = 1, OwnerServerId = 7,
                ProtocolServerIds = [1], ProtocolClientIds = [protocol.ClientId], CreatedAt = Now,
            },
            new CachedSession { Enabled = true, Status = "draft", ServerId = 2, OwnerServerId = 8, ViewerServerIds = [7], CreatedAt = Now.AddDays(-1) });
        var browser = new SessionBrowser(source);

        var result = await browser.ListAsync(new BrowseQuery(), Cancellation);
        Assert.Equal(["In Progress · Lysis (Missing)", "Just now"], result.Rows[0].Details);
        Assert.Equal(["Mine: "], await ListAsync(browser, new BrowseQuery { Filters = [1] }));
        Assert.Equal(["Untitled Session: Viewer"], await ListAsync(browser, new BrowseQuery { Filters = [2] }));
        Assert.Equal(["Mine: "], await ListAsync(browser, new BrowseQuery { Search = "lysis" }));
    }

    [Fact]
    public async Task JobsAreSplitIntoPersonalAndAssigned()
    {
        await SignedInAsync();
        await harness.SaveAsync(
            new CachedLabGroup { ServerId = 5, Name = "Core", IsMember = true },
            Job("Offline", "draft", null, null),
            Job("Mine", "submitted", 7, null, 7),
            Job("Staffed", "draft", 8, null, 7),
            Job("Group", "submitted", 8, 5),
            Job("Group draft", "draft", 8, 5),
            Job("Other", "submitted", 8, 6));
        var browser = new JobBrowser(source);

        Assert.Equal(["Mine: ", "Offline: Pending sync"], (await ListAsync(browser, new BrowseQuery())).Order());
        Assert.Equal(["Group: ", "Mine: ", "Staffed: "], (await ListAsync(browser, new BrowseQuery { Filters = [1, 0] })).Order());
        Assert.Equal(["Staffed: "], await ListAsync(browser, new BrowseQuery { Filters = [1, 1] }));
    }

    [Fact]
    public async Task StorageOpensALevelAtATime()
    {
        await harness.SaveAsync(
            new CachedStorageObject { ServerId = 1, ObjectType = "freezer", ObjectName = "Freezer" },
            new CachedStorageObject { ServerId = 2, ObjectType = "shelf", ObjectName = "Shelf", StoredAtServerId = 1 },
            new CachedStorageObject { ServerId = 3, ObjectType = "box", ObjectName = "Loop A", StoredAtServerId = 4 },
            new CachedStorageObject { ServerId = 4, ObjectType = "box", ObjectName = "Loop B", StoredAtServerId = 3 },
            new CachedStoredReagent { ServerId = 1, ReagentName = "Urea", ReagentUnit = "g", StorageObjectServerId = 1, Quantity = 5, CurrentQuantity = 1, LowStockThreshold = 2 },
            new CachedStoredReagent { ServerId = 2, ReagentName = "Tris", ReagentUnit = "mL", StorageObjectServerId = 2, Quantity = 5, CurrentQuantity = 5, Barcode = "X-1" });
        var browser = new StorageBrowser(source);

        Assert.Equal(["Freezer: "], await ListAsync(browser, new BrowseQuery()));
        Assert.Equal(["Shelf: ", "Urea: Low stock"], await ListAsync(browser, new BrowseQuery { Location = 1 }));
        Assert.Equal(["Shelf: ", "Tris: ", "Urea: Low stock"], await ListAsync(browser, new BrowseQuery { Location = 1, IsToggled = true }));
        var found = await browser.ListAsync(new BrowseQuery { Search = "x-1" }, Cancellation);
        Assert.Equal(["Freezer > Shelf", "5 mL (Current: 5 mL)", "X-1"], Assert.Single(found.Rows).Details);
        var loop = await browser.ListAsync(new BrowseQuery { Location = 3, IsToggled = true }, Cancellation);
        Assert.Equal(["Storage", "Loop B", "Loop A"], loop.Crumbs.Select(crumb => crumb.Title));
    }

    [Fact]
    public async Task HiddenInstrumentsAreOnlyShownToStaffWhoAsk()
    {
        await SignedInAsync(isStaff: true);
        await harness.SaveAsync(
            Instrument(1, "Astral", enabled: true),
            Instrument(2, "Broken", enabled: false),
            Instrument(3, "Own", enabled: false, owner: 7),
            Instrument(4, "Vaulted", enabled: true, vaulted: true));
        var browser = new InstrumentBrowser(source);

        Assert.Equal(["Astral", "Own"], (await browser.ListAsync(new BrowseQuery(), Cancellation)).Rows.Select(row => row.Title));
        var all = await browser.ListAsync(new BrowseQuery { IsToggled = true }, Cancellation);
        Assert.Equal(4, all.Rows.Count);
        Assert.NotEmpty(all.ToggleLabel);
    }

    [Fact]
    public async Task OpeningANotificationMarksItRead()
    {
        var reagent = new CachedStoredReagent { ServerId = 9, Quantity = 1, CurrentQuantity = 1 };
        await harness.SaveAsync(reagent);
        harness.On(
                "GET notifications/",
                SyncHarness.Page(
                    """{"id": "a", "title": "Service due", "message": "Astral", "priority": "urgent", "related_object_type": "instrument", "object_id": 4, "created_at": "2027-03-09T12:00:00Z"}""",
                    """{"id": "b", "title": "Low stock", "message": "Urea", "is_read": true, "related_object_type": "storedreagent", "object_id": 9, "created_at": "2027-03-10T11:00:00Z"}""",
                    """{"id": "c", "title": "Hello", "message": "From a person", "sender": 3}"""))
            .On("POST notifications/a/mark_read/", "{}");
        var browser = new NotificationBrowser(source);

        var rows = (await browser.ListAsync(new BrowseQuery(), Cancellation)).Rows;
        Assert.Equal(["Low stock", "Service due"], rows.Select(row => row.Title));
        Assert.Equal([new RecordLink.StoredReagent(reagent.ClientId), new RecordLink.Instrument(4)], rows.Select(row => row.Link));
        Assert.Equal(1, harness.Sync.Notifications.UnreadCount);
        await browser.OpenedAsync(rows[1], Cancellation);
        await browser.OpenedAsync(rows[0], Cancellation);

        Assert.Equal(0, harness.Sync.Notifications.UnreadCount);
        Assert.False(browser.HasUnread);
        Assert.Empty((await browser.ListAsync(new BrowseQuery { Filters = [1] }, Cancellation)).Rows);
        Assert.Single(harness.Requests, request => request.Route.StartsWith("POST", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AServerWithoutNotificationsSaysSo()
    {
        harness.On("GET notifications/", """{"detail": "Not found."}""", HttpStatusCode.NotFound);

        var result = await new NotificationBrowser(source).ListAsync(new BrowseQuery(), Cancellation);

        Assert.Equal("Notifications Unavailable", result.EmptyTitle);
    }

    private static CachedInstrumentJob Job(string name, string status, long? owner, long? group, params long[] staff) => new()
    {
        JobName = name, Status = status, OwnerServerId = owner, LabGroupServerId = group, StaffServerIds = [.. staff], ServerId = owner,
    };

    private static CachedInstrument Instrument(long id, string name, bool enabled, long? owner = null, bool vaulted = false) => new()
    {
        ServerId = id, InstrumentName = name, Enabled = enabled, IsVaulted = vaulted, OwnerServerId = owner,
        AcceptsBookings = true, AllowOverlappingBookings = false, MaintenanceOverdue = false,
    };

    private Task SignedInAsync(bool isStaff = false) => harness.SaveAsync(new InstanceMetadata { CurrentUserId = 7, IsStaff = isStaff });

    private async Task<List<string>> ListAsync(RecordBrowser browser, BrowseQuery query) =>
        [.. (await browser.ListAsync(query, Cancellation)).Rows.Select(row => $"{row.Title}: {string.Join(", ", row.Badges.Select(badge => badge.Text))}")];
}

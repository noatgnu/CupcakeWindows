using System.Net;
using Cupcake.Core.Browsing;
using Cupcake.Core.Browsing.Records;
using Cupcake.Core.Editing;
using Cupcake.Core.Networking;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Cupcake.Core.Tests.Browsing;
using Cupcake.Core.Tests.Sync;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Cupcake.Core.Tests.Editing;

public sealed class InstrumentEditTests : IDisposable
{
    private const long Me = 3;
    private const string Support = """
        {"id": 8, "vendor_name": "Acme", "vendor_contacts": [{"id": 31, "contact_name": "Kim", "contact_details": [{"id": 1, "contact_value": "kim@acme.example"}]}]}
        """;

    private readonly SyncHarness harness = new();
    private readonly CachedInstrument scanner = new()
    {
        ServerId = 2, InstrumentName = "Scanner", InstrumentDescription = "Slides", Enabled = true, AcceptsBookings = true,
        AllowOverlappingBookings = false, MaintenanceOverdue = false, OwnerServerId = 9,
    };

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private BrowseSource Source => new(harness.Notebook, harness.Sync, () => false, new FixedClock(DateTimeOffset.UnixEpoch));

    public void Dispose() => harness.Dispose();

    [Theory]
    [InlineData(true, false, true, "Edit Instrument|Disable Instrument|Delete Instrument", "Bookings|Maintenance|Support|Files|Access")]
    [InlineData(false, true, true, "", "Bookings|Maintenance|Files|Access")]
    [InlineData(false, false, true, "", "Bookings")]
    [InlineData(false, true, false, "", "")]
    [InlineData(true, false, false, "Edit Instrument|Enable Instrument|Delete Instrument", "Bookings|Maintenance|Support|Files|Access")]
    public async Task InstrumentsOfferWhatTheServerAllows(bool isStaff, bool canManage, bool isEnabled, string page, string sections)
    {
        scanner.Enabled = isEnabled;
        await SaveAsync(isStaff, scanner);
        harness.On("GET instruments/2/", """{"id": 2, "support_information": []}""")
            .On("GET instrument-permissions/", SyncHarness.Page(
                $$"""{"id": 1, "instrument": 2, "user": 3, "can_view": true, "can_book": true, "can_manage": {{(canManage ? "true" : "false")}}}"""));
        var shown = await RefreshAsync();
        Assert.Equal("Share Link and QR Label" + (page.Length > 0 ? $"|{page}" : ""), Labels(shown.Edits));
        Assert.Equal(sections, string.Join('|', shown.Sections.Where(section => section.Edits.Count > 0).Select(section => section.Title)));
        var listed = await new InstrumentBrowser(Source).ListAsync(new BrowseQuery(), Cancellation);
        Assert.Equal(isStaff, listed.Edits.Count > 0);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("""{"id": 1, "instrument": 2, "user": 3, "can_view": true, "can_book": false, "can_manage": false}""", false)]
    [InlineData("""{"id": 1, "instrument": 2, "user": 3, "can_view": true, "can_book": true, "can_manage": false}""", true)]
    public async Task OnlyPeopleWithAccessCanBook(string permission, bool canBook)
    {
        await SaveAsync(isStaff: false, scanner);
        var before = Assert.Single(Bookings((await RecordPage.For(Source, new RecordLink.Instrument(2)).LoadAsync([], Cancellation))!));
        Assert.StartsWith("Cupcake couldn't check", (await new RecordEditor(Source).OpenAsync(before.Edit, Cancellation)).Message, StringComparison.Ordinal);
        harness.On("GET instruments/2/", """{"id": 2, "support_information": []}""")
            .On("GET instrument-permissions/", permission.Length > 0 ? SyncHarness.Page(permission) : SyncHarness.Page());
        var edits = Bookings(await RefreshAsync());
        Assert.Equal(canBook, edits.Count > 0);
        foreach (var option in edits)
        {
            Assert.Empty((await new RecordEditor(Source).OpenAsync(option.Edit, Cancellation)).Message);
        }

        static RowList<EditOption> Bookings(DetailPage page) => page.Sections.Single(section => section.Title == "Bookings").Edits;
    }

    [Fact]
    public async Task ABookingIsSavedAtOnceAndSentLater()
    {
        await SaveAsync(isStaff: false, scanner);
        var edit = new RecordEdit.BookInstrument(2);
        var form = await new RecordEditor(Source).OpenAsync(edit, Cancellation);
        var values = form.CreateValues();
        values["description"] = "Slides";
        values["hasEnd"] = true;
        values["end"] = DateTimeOffset.UnixEpoch;
        Assert.Equal("The end time must be after the start time.", form.ProblemWith(values));

        await RunAsync(edit, ("description", "Slides"), ("maintenance", true));
        var booking = await harness.ReadAsync(context => context.InstrumentUsages.SingleAsync(Cancellation));
        Assert.Equal((2, null, true, false), (booking.InstrumentServerId, booking.TimeEnded, booking.Maintenance, booking.Approved));
        Assert.Equal(DateTimeOffset.UnixEpoch, ApiDate.Parse(booking.TimeStarted));
        Assert.Equal(OutboxOperationType.CreateInstrumentUsage, Assert.Single(await harness.EntriesAsync()).OperationType);
        Assert.Empty(harness.Requests);
    }

    [Fact]
    public async Task DisablingKeepsTheOtherSettings()
    {
        await SaveAsync(isStaff: true, scanner);
        harness.On("PATCH instruments/2/", """
            {"id": 2, "instrument_name": "Scanner", "enabled": false, "accepts_bookings": true, "allow_overlapping_bookings": false, "maintenance_overdue": false}
            """);
        await RunAsync(new RecordEdit.SwitchInstrument(2, false));
        Assert.Equal(
            """{"instrument_name":"Scanner","instrument_description":"Slides","enabled":false,"accepts_bookings":true,"allow_overlapping_bookings":false}""",
            Assert.Single(harness.Requests).Body);
        Assert.False(await harness.ReadAsync(context => context.Instruments.Select(row => row.Enabled).SingleAsync(Cancellation)));
    }

    [Fact]
    public async Task DeletingAnInstrumentRemovesItsBookingsAndKeepsItsJobs()
    {
        var job = new CachedInstrumentJob { ServerId = 4, InstrumentServerId = 2 };
        await SaveAsync(isStaff: true, scanner, job, new CachedMaintenanceLog { ServerId = 6, InstrumentServerId = 2, InstrumentName = "Scanner" });
        await RunAsync(new RecordEdit.BookInstrument(2), ("description", "Slides"));
        await Assert.ThrowsAsync<ApiHttpException>(() => RunAsync(new RecordEdit.DeleteInstrument(2)));
        Assert.Single(await harness.EntriesAsync());

        harness.On("DELETE instruments/2/", "", HttpStatusCode.NoContent);
        Assert.True((await RunAsync(new RecordEdit.DeleteInstrument(2))).ClosesRecord);
        Assert.Empty(await harness.EntriesAsync());
        Assert.Null((await harness.RowAsync<CachedInstrumentJob>(job.ClientId)).InstrumentServerId);
        Assert.Equal(0, await harness.ReadAsync(async context =>
            await context.InstrumentUsages.CountAsync(Cancellation) + await context.MaintenanceLogs.CountAsync(Cancellation)));
    }

    [Fact]
    public async Task AContactJoinsTheOnesAlreadyThere()
    {
        await SaveAsync(isStaff: true, scanner);
        harness.On("GET instruments/2/", $$"""{"id": 2, "support_information": [{{Support}}]}""")
            .On("GET support-information/8/", Support)
            .On("POST external-contact-details/", """{"id": 50}""")
            .On("POST external-contacts/", """{"id": 32, "contact_name": "Lee"}""")
            .On("PATCH support-information/8/", Support);
        var shown = (await RefreshAsync()).Sections.Single(section => section.Title == "Support");
        var contact = Assert.IsType<EntryItem>(shown.Items[^1]);
        Assert.Equal(("Kim", "Vendor contact", "kim@acme.example"), (contact.Title, contact.Detail, contact.Text));

        await RunAsync(new RecordEdit.AddContact(8, AsVendor: true), ("name", "Lee"), ("phone", " 123 "));
        Assert.Equal("""{"contact_name":"Lee","contact_details_ids":[50]}""", Sent("POST external-contacts/"));
        Assert.Equal("""{"vendor_contacts_ids":[31,32],"manufacturer_contacts_ids":[]}""", Sent("PATCH support-information/8/"));
    }

    [Theory]
    [InlineData("", null, false, "Enter a vendor, manufacturer or serial number.")]
    [InlineData("Acme", 1.5, false, "Enter the maintenance interval as a whole number of days.")]
    [InlineData("Acme", 30.0, true, "Choose the warranty dates.")]
    [InlineData("Acme", null, false, null)]
    public async Task SupportDetailsAreChecked(string vendor, double? frequency, bool hasWarranty, string? expected)
    {
        var form = await new RecordEditor(Source).OpenAsync(new RecordEdit.AddSupport(2), Cancellation);
        var values = form.CreateValues();
        (values["vendor"], values["frequency"], values["warranty"]) = (vendor, frequency, hasWarranty);
        Assert.Equal(expected, form.ProblemWith(values));
    }

    [Fact]
    public async Task GivingAccessAgainChangesWhatSomeoneAlreadyHas()
    {
        const string Known = """{"id": 1, "instrument": 2, "user": 7, "can_view": true, "can_book": false, "can_manage": false}""";
        harness.On("GET instrument-permissions/", SyncHarness.Page(Known))
            .On("PATCH instrument-permissions/1/", Known)
            .On("POST instrument-permissions/", Known);
        await RunAsync(new RecordEdit.GiveInstrumentAccess(2), ("people", new RowList<string>(["7", "8"])));
        Assert.Equal("""{"can_view":true,"can_book":true,"can_manage":false}""", Sent("PATCH instrument-permissions/1/"));
        Assert.Equal("""{"user":8,"instrument":2,"can_view":true,"can_book":true,"can_manage":false}""", Sent("POST instrument-permissions/"));
    }

    [Theory]
    [InlineData("/media/manual.pdf?token=1", "https://lab.example.org/media/manual.pdf?token=1")]
    [InlineData("https://files.example.org/manual.pdf", "https://files.example.org/manual.pdf")]
    [InlineData("file:///C:/Windows/System32/calc.exe", null)]
    [InlineData("ms-settings:network", null)]
    public async Task OnlyWebAddressesAreOpened(string address, string? opened)
    {
        var opening = RunAsync(new RecordEdit.OpenFile(address));
        if (opened is null)
        {
            await Assert.ThrowsAsync<SyncException>(() => opening);
        }
        else
        {
            Assert.Equal(new Uri(opened), (await opening).OpensPage);
        }
    }

    [Theory]
    [InlineData("""{"maintenance_log_annotation_id": 3}""", null)]
    [InlineData("""{"annotation_id": 3, "warning": "Not allowed to attach"}""", "Not allowed to attach")]
    public async Task AnUploadCountsOnlyOnceItIsAttached(string reply, string? problem)
    {
        var file = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(file, "report", Cancellation);
            harness.On("POST upload/maintenance-log-annotation-chunks/", reply);
            var attaching = RunAsync(new RecordEdit.AttachToMaintenance(6), ("file", file));
            if (problem is null)
            {
                Assert.True((await attaching).Refreshes);
            }
            else
            {
                Assert.Equal(problem, (await Assert.ThrowsAsync<SyncException>(() => attaching)).Message);
            }
        }
        finally
        {
            File.Delete(file);
        }
    }

    private static string Labels(IEnumerable<EditOption> options) => string.Join('|', options.Select(option => option.Label));

    private string Sent(string route) => harness.Requests.Single(request => request.Route == route).Body;

    private async Task<DetailPage> RefreshAsync()
    {
        var page = RecordPage.For(Source, new RecordLink.Instrument(2));
        await page.RefreshAsync([], includesNotes: false, Cancellation);
        return (await page.LoadAsync([], Cancellation))!;
    }

    private async Task<EditResult> RunAsync(RecordEdit edit, params (string Key, object? Value)[] entries)
    {
        var form = await new RecordEditor(Source).OpenAsync(edit, Cancellation);
        var values = form.CreateValues();
        foreach (var (key, value) in entries)
        {
            values[key] = value;
        }

        return await form.SubmitAsync(values, Cancellation);
    }

    private Task SaveAsync(bool isStaff, params object[] rows) =>
        harness.SaveAsync([new InstanceMetadata { CurrentUserId = Me, IsStaff = isStaff }, .. rows]);
}

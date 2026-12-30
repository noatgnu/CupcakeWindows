using System.Globalization;
using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Networking.Instruments;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Browsing.Records;

internal sealed class InstrumentPage(BrowseSource source, long serverId) : RecordPage(source)
{
    private const int MaximumBookings = 100;
    private IReadOnlyList<SupportInformationDto>? support;

    public static EntryItem EntryFor(CachedInstrumentUsage usage, string title, BrowseSource source) =>
        new(title, source.Moments.Range(usage.TimeStarted, usage.TimeEnded))
        {
            Text = usage.UsageDescription,
            Badges =
            [
                usage.Approved ? new Badge("Approved", BadgeTone.Good) : new Badge("Pending", BadgeTone.Caution),
                .. usage.Maintenance ? new[] { new Badge("Maintenance") } : [],
                .. source.SyncState(usage.ServerId),
            ],
        };

    public override async Task RefreshAsync(DetailChoices choices, bool includesNotes, CancellationToken cancellationToken = default)
    {
        if (Source.Sync is { } sync)
        {
            await sync.Records.InstrumentAsync(serverId, cancellationToken).ConfigureAwait(false);
            support = await sync.Records.SupportAsync(serverId, cancellationToken).ConfigureAwait(false);
        }
    }

    private protected override async Task<DetailPage?> ReadAsync(
        NotebookContext context, Viewer viewer, DetailChoices choices, CancellationToken cancellationToken)
    {
        if (await context.Instruments.FirstOrDefaultAsync(row => row.ServerId == serverId, cancellationToken).ConfigureAwait(false)
            is not { } instrument)
        {
            return null;
        }

        var bookings = await context.InstrumentUsages.Where(row => row.InstrumentServerId == serverId).ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var logs = await context.MaintenanceLogs.Where(row => row.InstrumentServerId == serverId && !row.IsTemplate).ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var metadata = await MetadataFields.LoadAsync(context, instrument.MetadataTableServerId, cancellationToken).ConfigureAwait(false);
        var description = HtmlReader.Read(instrument.InstrumentDescription);
        return new DetailPage(
            instrument.InstrumentName,
            [
                new DetailSection("Info", [
                    .. instrument.MaintenanceOverdue ? new DetailItem[] { new NoticeItem("Maintenance overdue", BadgeTone.Caution) } : [],
                    .. description.IsEmpty ? new DetailItem[0] : [new TextItem(description)],
                    new FieldItem("Overlapping bookings", instrument.AllowOverlappingBookings ? "Allowed" : "Not allowed"),
                ]),
                new DetailSection("Bookings", [
                    .. bookings
                        .OrderByDescending(row => ApiDate.Parse(row.TimeStarted))
                        .Take(MaximumBookings)
                        .Select(row => EntryFor(row, row.Maintenance ? "Maintenance" : "Booking", Source)),
                ]) { EmptyMessage = "No bookings." },
                new DetailSection("Metadata", metadata) { EmptyMessage = "No metadata." },
                new DetailSection("Maintenance", [
                    .. logs.OrderByDescending(row => ApiDate.Parse(row.MaintenanceDate)).Select(EntryFor),
                ]) { EmptyMessage = "No maintenance logs." },
                .. SupportSections(),
            ])
        {
            Badges = [.. BadgesFor(instrument)],
        };
    }

    internal static IEnumerable<Badge> BadgesFor(CachedInstrument instrument) =>
    [
        instrument.Enabled ? new Badge("Enabled", BadgeTone.Good) : new Badge("Disabled"),
        .. instrument.AcceptsBookings ? new[] { new Badge("Accepts Bookings") } : [],
        .. Badge.For(instrument),
    ];

    private static string Contacts(IReadOnlyList<ExternalContactDto>? contacts) => string.Join('\n', (contacts ?? []).Select(contact =>
        string.Join(" · ", (contact.ContactDetails ?? [])
            .Select(detail => detail.ContactValue)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Prepend(contact.ContactName))));

    private EntryItem EntryFor(CachedMaintenanceLog log) =>
        new(Labels.Status(log.MaintenanceType), Source.Moments.Absolute(log.MaintenanceDate))
        {
            Text = string.Join('\n', new[] { HtmlReader.PlainText(log.MaintenanceDescription), HtmlReader.PlainText(log.MaintenanceNotes) }
                .Where(text => text.Length > 0)),
            Badges = [new Badge(Labels.Status(log.Status), log.Status == "completed" ? BadgeTone.Good : BadgeTone.Neutral)],
        };

    private IEnumerable<DetailSection> SupportSections()
    {
        if (support is null)
        {
            return [new DetailSection("Support", []) { EmptyMessage = "Support details are shown when Cupcake can reach the server." }];
        }

        return support.Count == 0
            ? [new DetailSection("Support", []) { EmptyMessage = "No support details." }]
            : support.Select(details => new DetailSection("Support", [.. FieldsFor(details)]) { EmptyMessage = "No support details." });
    }

    private IEnumerable<FieldItem> FieldsFor(SupportInformationDto details)
    {
        var (ending, tone) = Warranty.StateOn(Source.Moments.Today, details.WarrantyEndDate) switch
        {
            WarrantyState.Expired => (" (expired)", BadgeTone.Critical),
            WarrantyState.EndingSoon => (" (ending soon)", BadgeTone.Caution),
            _ => ("", BadgeTone.Neutral),
        };
        var fields = new[]
        {
            new FieldItem("Vendor", details.VendorName ?? ""),
            new FieldItem("Vendor contacts", Contacts(details.VendorContacts)),
            new FieldItem("Manufacturer", details.ManufacturerName ?? ""),
            new FieldItem("Manufacturer contacts", Contacts(details.ManufacturerContacts)),
            new FieldItem("Serial number", details.SerialNumber ?? ""),
            new FieldItem("Location", details.LocationName ?? ""),
            new FieldItem(
                "Maintenance",
                details.MaintenanceFrequencyDays is > 0 and var days
                    ? days == 1 ? "Every day" : string.Create(CultureInfo.CurrentCulture, $"Every {days} days")
                    : ""),
            new FieldItem("Warranty starts", Source.Moments.Day(details.WarrantyStartDate)),
            new FieldItem("Warranty ends", string.IsNullOrEmpty(details.WarrantyEndDate) ? "" : Source.Moments.Day(details.WarrantyEndDate) + ending, tone),
        };
        return fields.Where(field => field.Value.Length > 0);
    }
}

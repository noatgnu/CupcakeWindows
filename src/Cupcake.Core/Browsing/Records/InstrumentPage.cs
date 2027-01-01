using System.Globalization;
using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Editing;
using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Networking.Instruments;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Browsing.Records;

internal sealed class InstrumentPage(BrowseSource source, long serverId) : NotebookPage(source)
{
    private const int MaximumBookings = 100;
    private InstrumentManagement? management;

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
            management = await sync.Records.ManagementAsync(serverId, cancellationToken).ConfigureAwait(false);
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
        var isSaved = Source.Sync is not null && instrument.MissingSince is null;
        var mine = management?.Permissions.FirstOrDefault(row => row.User == viewer.UserId);
        var isOwner = viewer.UserId is { } user && instrument.OwnerServerId == user;
        var canChange = isSaved && viewer.IsStaff;
        var canManage = isSaved && (viewer.IsStaff || (instrument.Enabled && (isOwner || mine is { CanManage: true })));
        var canBook = instrument.MissingSince is null
            && (viewer.IsStaff || (instrument is { Enabled: true, AcceptsBookings: true } && (management is null || isOwner || mine is { CanBook: true })));
        var isAccessKnown = Source.Sync is null || management is not null || viewer.IsStaff || isOwner;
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
                ])
                {
                    EmptyMessage = "No bookings.",
                    Edits = canBook ? [new EditOption("Book", new RecordEdit.BookInstrument(serverId, isAccessKnown)) { IsPrimary = true }] : [],
                },
                new DetailSection("Metadata", metadata) { EmptyMessage = "No metadata." },
                new DetailSection("Maintenance", [
                    .. logs.OrderByDescending(row => ApiDate.Parse(row.MaintenanceDate)).Select(LinkFor),
                ])
                {
                    EmptyMessage = "No maintenance logs.",
                    Edits = canManage ? [new EditOption("Log Maintenance", new RecordEdit.LogMaintenance(serverId)) { IsPrimary = true }] : [],
                },
                .. SupportSections(canChange),
                FilesSection(canManage),
                .. canManage && management is not null ? [AccessSection(management.Permissions)] : Array.Empty<DetailSection>(),
            ])
        {
            Edits = [.. EditsFor(instrument, isSaved, canChange)],
            Badges = [.. BadgesFor(instrument)],
        };
    }

    internal static IEnumerable<Badge> BadgesFor(CachedInstrument instrument) =>
    [
        instrument.Enabled ? new Badge("Enabled", BadgeTone.Good) : new Badge("Disabled"),
        .. instrument.AcceptsBookings ? new[] { new Badge("Accepts Bookings") } : [],
        .. Badge.For(instrument),
    ];

    private static IEnumerable<EntryItem> Contacts(IReadOnlyList<ExternalContactDto>? contacts, string kind, bool canChange) =>
        (contacts ?? []).Select(contact => new EntryItem(contact.ContactName, kind)
        {
            Text = string.Join('\n', (contact.ContactDetails ?? []).Select(detail => detail.ContactValue).Where(value => !string.IsNullOrWhiteSpace(value))),
            Edits = canChange
                ? [new EditOption("Remove Contact", new RecordEdit.RemoveContact(contact.Id, contact.ContactName)) { IsDestructive = true }]
                : [],
        });

    private static EntryItem EntryFor(InstrumentPermissionDto permission)
    {
        var person = permission.UserUsername ?? string.Create(CultureInfo.InvariantCulture, $"User {permission.User}");
        return new EntryItem(person, string.IsNullOrWhiteSpace(permission.UserDisplayName) || permission.UserDisplayName == person ? "" : permission.UserDisplayName)
        {
            Badges =
            [
                .. new[] { ("Can view", permission.CanView), ("Can book", permission.CanBook), ("Can manage", permission.CanManage) }
                    .Where(right => right.Item2)
                    .Select(right => new Badge(right.Item1)),
            ],
            Edits =
            [
                new EditOption("Change Access", new RecordEdit.ChangeInstrumentAccess(permission.Id)) { IsPrimary = true },
                new EditOption("Remove Access", new RecordEdit.RemoveInstrumentAccess(permission.Id, person)) { IsDestructive = true },
            ],
        };
    }

    private static IEnumerable<EditOption> SupportEdits(long id) =>
    [
        new EditOption("Edit", new RecordEdit.EditSupport(id)) { IsPrimary = true },
        new EditOption("Add Vendor Contact", new RecordEdit.AddContact(id, AsVendor: true)),
        new EditOption("Add Manufacturer Contact", new RecordEdit.AddContact(id, AsVendor: false)),
        new EditOption("Delete Support Details", new RecordEdit.DeleteSupport(id)) { IsDestructive = true },
    ];

    private IEnumerable<EditOption> EditsFor(CachedInstrument instrument, bool isSaved, bool canChange)
    {
        if (isSaved)
        {
            yield return new EditOption("Share Link and QR Label", new RecordEdit.Share(new RecordLink.Instrument(serverId)));
        }

        if (canChange)
        {
            yield return new EditOption("Edit Instrument", new RecordEdit.EditInstrument(serverId));
            yield return new EditOption(
                instrument.Enabled ? "Disable Instrument" : "Enable Instrument", new RecordEdit.SwitchInstrument(serverId, !instrument.Enabled));
            yield return new EditOption("Delete Instrument", new RecordEdit.DeleteInstrument(serverId)) { IsDestructive = true };
        }
    }

    private LinkItem LinkFor(CachedMaintenanceLog log) =>
        new(Labels.Status(log.MaintenanceType), new RecordLink.MaintenanceLog(log.ServerId))
        {
            Detail = string.Join(
                " · ",
                new[] { Source.Moments.Absolute(log.MaintenanceDate), HtmlReader.SingleLine(log.MaintenanceDescription) }.Where(text => text.Length > 0)),
            Badges = [MaintenancePage.BadgeFor(log.Status)],
        };

    private DetailSection AccessSection(IReadOnlyList<InstrumentPermissionDto> permissions) => new("Access", [.. permissions.Select(EntryFor)])
    {
        EmptyMessage = "No one has been given access.",
        Edits = [new EditOption("Give Access", new RecordEdit.GiveInstrumentAccess(serverId)) { IsPrimary = true }],
    };

    private DetailSection FilesSection(bool canManage) => new("Files", [
        .. (management?.Files ?? []).Select(file => new EntryItem(file.DisplayName, file.FolderName ?? "")
        {
            Text = !string.IsNullOrEmpty(file.AnnotationName) && file.AnnotationText != file.AnnotationName ? HtmlReader.PlainText(file.AnnotationText) : "",
            Edits =
            [
                .. string.IsNullOrEmpty(file.FileUrl)
                    ? new EditOption[0]
                    : [new EditOption("Open", new RecordEdit.OpenFile(file.FileUrl)) { IsPrimary = true }],
                .. canManage
                    ? new[] { new EditOption("Delete File", new RecordEdit.DeleteFile(file.Id, file.DisplayName, IsMaintenance: false)) { IsDestructive = true } }
                    : [],
            ],
        }),
    ])
    {
        EmptyMessage = management is null ? "Files are shown when Cupcake can reach the server." : "No files.",
        Edits = canManage ? [new EditOption("Add File", new RecordEdit.AddInstrumentFile(serverId)) { IsPrimary = true }] : [],
    };

    private IEnumerable<DetailSection> SupportSections(bool canChange)
    {
        RowList<EditOption> adds = canChange && management is not null
            ? [new EditOption("Add Support Details", new RecordEdit.AddSupport(serverId)) { IsPrimary = true }]
            : [];
        if (management is null || management.Support.Count == 0)
        {
            return
            [
                new DetailSection("Support", [])
                {
                    EmptyMessage = management is null ? "Support details are shown when Cupcake can reach the server." : "No support details.",
                    Edits = adds,
                },
            ];
        }

        return management.Support.Select((details, index) => new DetailSection(
            "Support",
            [
                .. FieldsFor(details),
                .. Contacts(details.VendorContacts, "Vendor contact", canChange),
                .. Contacts(details.ManufacturerContacts, "Manufacturer contact", canChange),
            ])
        {
            EmptyMessage = "No support details.",
            Edits = canChange ? [.. SupportEdits(details.Id), .. index == 0 ? adds.Select(option => option with { IsPrimary = false }) : []] : [],
        });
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
            new FieldItem("Manufacturer", details.ManufacturerName ?? ""),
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

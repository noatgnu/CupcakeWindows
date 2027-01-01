using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Editing;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Browsing.Records;

internal sealed class StoredReagentPage(BrowseSource source, Guid clientId) : NotebookPage(source)
{
    public override Task RefreshAsync(DetailChoices choices, bool includesNotes, CancellationToken cancellationToken = default) =>
        Source.Sync?.Records.StoredReagentAsync(clientId, cancellationToken) ?? Task.CompletedTask;

    private protected override async Task<DetailPage?> ReadAsync(
        NotebookContext context, Viewer viewer, DetailChoices choices, CancellationToken cancellationToken)
    {
        if (await context.StoredReagents.FirstOrDefaultAsync(row => row.ClientId == clientId, cancellationToken).ConfigureAwait(false)
            is not { } stored)
        {
            return null;
        }

        var reagent = await context.Reagents
            .FirstOrDefaultAsync(
                row => row.ClientId == stored.ReagentClientId || (row.ServerId != null && row.ServerId == stored.ReagentServerId), cancellationToken)
            .ConfigureAwait(false);
        var unit = stored.ReagentUnit ?? reagent?.Unit;
        var locations = await StorageTree.LoadAsync(context, cancellationToken).ConfigureAwait(false);
        var path = locations.PathOf(stored.StorageObjectServerId);
        var history = await context.ReagentActions
            .Where(row => row.StoredReagentClientId == clientId)
            .OrderByDescending(row => row.CreatedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var documents = await context.StoredReagentAnnotations
            .Where(row => row.StoredReagentServerId == stored.ServerId)
            .OrderBy(row => row.FolderName)
            .ThenBy(row => row.ServerId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var subscription = await context.ReagentSubscriptions
            .FirstOrDefaultAsync(row => row.StoredReagentServerId == stored.ServerId, cancellationToken)
            .ConfigureAwait(false);
        var title = stored.ReagentName ?? reagent?.Name ?? "Unknown Reagent";
        var isLow = stored.LowStockThreshold is { } threshold && stored.CurrentQuantity <= threshold;
        var notes = HtmlReader.Read(stored.Notes);
        var isSaved = stored.ServerId is not null && stored.MissingSince is null && Source.Sync is not null;
        return new DetailPage(
            title,
            [
                .. string.IsNullOrEmpty(stored.PngBase64)
                    ? new DetailSection[0]
                    : [new DetailSection("Image", [new ImageItem(stored.PngBase64, title)])],
                new DetailSection("Stock", [
                    new FieldItem("Location", path.Length > 0 ? path : stored.StorageObjectName ?? "None"),
                    new FieldItem("Quantity", Quantities.WithUnit(stored.Quantity, unit)),
                    new FieldItem(
                        "Current Quantity", Quantities.WithUnit(stored.CurrentQuantity, unit), isLow ? BadgeTone.Caution : BadgeTone.Neutral),
                    .. Optional("Molecular Weight", stored.MolecularWeight is { } weight ? $"{Quantities.Format(weight)} g/mol" : null),
                    .. Optional("Barcode", stored.Barcode),
                    .. Optional("Expires", Source.Moments.Day(stored.ExpirationDate)),
                    .. Optional("Low Stock Threshold", stored.LowStockThreshold is { } low ? Quantities.WithUnit(low, unit) : null),
                    new FieldItem("Access", AccessTo(stored)),
                ]),
                .. notes.IsEmpty ? new DetailSection[0] : [new DetailSection("Notes", [new TextItem(notes)])],
                new DetailSection("History", [
                    .. history.Select(row => new EntryItem(
                        $"{Labels.Status(row.ActionType)} {Quantities.WithUnit(row.Quantity, unit)}", Source.Moments.Relative(row.CreatedAt))
                    {
                        Text = row.Notes ?? "",
                        Badges = [.. Source.SyncState(row.ServerId)],
                    }),
                ]) { EmptyMessage = "No stock changes yet." },
                new DetailSection("Metadata", await MetadataFields.LoadAsync(context, stored.MetadataTableServerId, cancellationToken)
                    .ConfigureAwait(false)) { EmptyMessage = "No metadata." },
                new DetailSection("Documents", [
                    .. documents.Where(row => !row.Scratched).Select(row => new EntryItem(HtmlReader.SingleLine(row.AnnotationText), row.FolderName)
                    {
                        Edits = isSaved ? [new EditOption("Delete Document", new RecordEdit.DeleteDocument(row.ServerId)) { IsDestructive = true }] : [],
                    }),
                ])
                {
                    EmptyMessage = "No documents.",
                    Edits = isSaved ? [new EditOption("Add Document", new RecordEdit.AddDocument(clientId)) { IsPrimary = true }] : [],
                },
                new DetailSection("Notifications", [
                    new FieldItem("Low Stock", subscription is { NotifyOnLowStock: true } ? "On" : "Off"),
                    new FieldItem("Expiry", subscription is { NotifyOnExpiry: true } ? "On" : "Off"),
                ])
                {
                    Edits = isSaved
                        ? [new EditOption("Change Notifications", new RecordEdit.ChangeStockNotifications(clientId)) { IsPrimary = true }]
                        : [],
                },
            ])
        {
            Edits = stored.MissingSince is not null ? [] :
            [
                new EditOption("Record Action", new RecordEdit.RecordStock(clientId)) { IsPrimary = true },
                new EditOption("Edit Reagent", new RecordEdit.EditStoredReagent(clientId)),
                new EditOption("Manage Access", new RecordEdit.ManageAccess(new RecordLink.StoredReagent(clientId))),
                .. isSaved
                    ? new[] { new EditOption("Share Link and QR Label", new RecordEdit.Share(new RecordLink.StoredReagent(clientId))) }
                    : [],
                new EditOption("Delete Stored Reagent", new RecordEdit.DeleteStoredReagent(clientId)) { IsDestructive = true },
            ],
            Badges =
            [
                .. isLow ? new[] { new Badge("Low stock", BadgeTone.Caution) } : [],
                .. Source.SyncState(stored.ServerId),
                .. Badge.For(stored),
            ],
        };
    }

    private static IEnumerable<FieldItem> Optional(string label, string? value) =>
        string.IsNullOrWhiteSpace(value) ? [] : [new FieldItem(label, value)];

    private static string AccessTo(CachedStoredReagent stored)
    {
        if (!stored.Shareable)
        {
            return "Private";
        }

        if (stored.AccessAll)
        {
            return "Everyone";
        }

        string[] parts =
        [
            .. stored.AccessLabGroups.Count > 0 ? new[] { Quantities.Count(stored.AccessLabGroups.Count, "lab group") } : [],
            .. stored.AccessUsers.Count > 0 ? new[] { Quantities.Count(stored.AccessUsers.Count, "user") } : [],
        ];
        return parts.Length > 0 ? string.Join(", ", parts) : "Shareable (Owner only)";
    }
}

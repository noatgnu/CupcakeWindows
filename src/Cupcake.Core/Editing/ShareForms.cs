using System.Globalization;
using Cupcake.Core.Browsing;
using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Editing;

internal sealed class ShareForms(BrowseSource source)
{
    public async Task<EditForm> OpenAsync(RecordLink record, CancellationToken cancellationToken) => new()
    {
        Title = "Share Link and QR Label",
        Message = "The web link opens in browsers and in Cupcake. The compact link makes a smaller code for tiny labels and only opens in Cupcake.",
        SubmitLabel = "",
        Fields =
        [
            new ShareField("share", "Link", await source.ReadAsync(
                (context, _) => LabelAsync(context, record, cancellationToken), cancellationToken).ConfigureAwait(false)),
        ],
    };

    private static string Join(params string?[] parts) => string.Join(" · ", parts.Where(part => !string.IsNullOrWhiteSpace(part)));

    private async Task<ShareLabel> LabelAsync(NotebookContext context, RecordLink record, CancellationToken cancellationToken)
    {
        switch (record)
        {
            case RecordLink.StoredReagent(var clientId):
            {
                var row = await context.RequireAsync<CachedStoredReagent>(clientId, cancellationToken).ConfigureAwait(false);
                var id = row.ServerId ?? throw new ParentNotSyncedException();
                var places = await StorageTree.LoadAsync(context, cancellationToken).ConfigureAwait(false);
                return new ShareLabel(
                    "REAGENT",
                    row.ReagentName ?? "Unknown Reagent",
                    Join(places.PathOf(row.StorageObjectServerId), Quantities.WithUnit(row.CurrentQuantity, row.ReagentUnit)),
                    Join(string.IsNullOrWhiteSpace(row.Barcode) ? null : $"Barcode: {row.Barcode}", Text($"ID #{id}")),
                    row.StorageObjectServerId is { } place
                        ? Links($"storage/{place}?reagentId={id}", $"reagent/{id}?storage={place}")
                        : Links(null, $"reagent/{id}"));
            }

            case RecordLink.Location(var id):
            {
                var row = await context.StorageObjects.FirstOrDefaultAsync(place => place.ServerId == id, cancellationToken).ConfigureAwait(false)
                    ?? throw new SyncException(RowQueries.MissingRow);
                var type = Labels.Status(row.ObjectType);
                return new ShareLabel(
                    "STORAGE",
                    row.ObjectName,
                    row.StoredAtServerId is { } parent
                        ? (await StorageTree.LoadAsync(context, cancellationToken).ConfigureAwait(false)).PathOf(parent)
                        : "",
                    Join(type, Text($"ID #{id}")),
                    Links($"storage/{id}", $"storage/{id}"));
            }

            case RecordLink.Instrument(var id):
            {
                var row = await context.Instruments.FirstOrDefaultAsync(instrument => instrument.ServerId == id, cancellationToken).ConfigureAwait(false)
                    ?? throw new SyncException(RowQueries.MissingRow);
                return new ShareLabel(
                    "INSTRUMENT",
                    row.InstrumentName,
                    HtmlReader.SingleLine(row.InstrumentDescription),
                    Text($"Instrument #{id}"),
                    Links($"instruments/{id}", $"instrument/{id}"));
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(record), record, null);
        }
    }

    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    private RowList<FormOption> Links(FormattableString? page, FormattableString compact) =>
    [
        .. page is not null && source.WebAddress is { } origin
            ? new[] { new FormOption($"{origin}/{Text(page)}", "Web link") }
            : [],
        new FormOption($"cupcake://{Text(compact)}", "Compact link"),
    ];
}

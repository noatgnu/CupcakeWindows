using System.Globalization;
using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Editing;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Browsing.Records;

public sealed class InstrumentBrowser(BrowseSource source) : RecordBrowser(source)
{
    public override string Name => "Instruments";

    public override string SearchHint => "Search instruments";

    public static string RowId(long serverId) => string.Create(CultureInfo.InvariantCulture, $"instrument-{serverId}");

    public override Task<BrowseResult> ListAsync(BrowseQuery query, CancellationToken cancellationToken = default) => Source.ReadAsync(
        async (context, viewer) =>
        {
            var instruments = await context.Instruments.Where(row => row.MissingSince == null).ToListAsync(cancellationToken).ConfigureAwait(false);
            var shown = instruments
                .Where(row => (row.OwnerServerId is { } owner && owner == viewer.UserId)
                    || (row.Enabled && !row.IsVaulted)
                    || (viewer.IsStaff && query.IsToggled))
                .Where(row => query.Matches(row.InstrumentName))
                .OrderBy(row => row.InstrumentName, StringComparer.CurrentCultureIgnoreCase)
                .Select(row => new BrowseRow(RowId(row.ServerId), row.InstrumentName, new RecordLink.Instrument(row.ServerId))
                {
                    Details = HtmlReader.SingleLine(row.InstrumentDescription) is { Length: > 0 } description ? [description] : [],
                    Badges =
                    [
                        .. row.MaintenanceOverdue ? new[] { new Badge("Maintenance overdue", BadgeTone.Caution) } : [],
                        .. InstrumentPage.BadgesFor(row),
                    ],
                });
            return new BrowseResult([.. shown], "No Instruments", "Instruments from your server appear here after a sync.")
            {
                Edits = viewer.IsStaff && Source.Sync is not null ? [new EditOption("New Instrument", new RecordEdit.NewInstrument()) { IsPrimary = true }] : [],
                ToggleLabel = viewer.IsStaff ? "Show all (admin)" : "",
            };
        },
        cancellationToken);
}

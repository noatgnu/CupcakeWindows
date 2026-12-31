using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Editing;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Browsing.Records;

public sealed class StorageBrowser(BrowseSource source) : RecordBrowser(source)
{
    public override string Name => "Storage";

    public override string SearchHint => "Search reagents";

    public override async Task<BrowseResult> ListAsync(BrowseQuery query, CancellationToken cancellationToken = default)
    {
        var searches = query.Search.Trim().Length > 0;
        return await Source.ReadAsync(
            async (context, _) =>
            {
                var tree = await StorageTree.LoadAsync(context, cancellationToken).ConfigureAwait(false);
                var here = tree.Ancestry(query.Location);
                long? location = here.Count > 0 ? here[^1].Id : null;
                var included = location is not { } id ? null : query.IsToggled ? tree.Inside(id) : new HashSet<long> { id };
                var stored = location is null && !searches
                    ? []
                    : await context.StoredReagents
                        .Where(row => row.MissingSince == null)
                        .Select(row => new
                        {
                            row.ClientId,
                            row.ServerId,
                            row.StorageObjectServerId,
                            row.Quantity,
                            row.CurrentQuantity,
                            row.LowStockThreshold,
                            row.Barcode,
                            row.Notes,
                            row.ReagentClientId,
                            row.ReagentServerId,
                            row.ReagentName,
                            row.ReagentUnit,
                        })
                        .ToListAsync(cancellationToken)
                        .ConfigureAwait(false);
                var catalogue = stored.Count == 0 ? [] : await context.Reagents.ToListAsync(cancellationToken).ConfigureAwait(false);
                var byClient = catalogue.ToDictionary(reagent => reagent.ClientId);
                var byServer = catalogue.Where(reagent => reagent.ServerId is not null).ToLookup(reagent => reagent.ServerId);
                var places = tree.ChildrenOf(location)
                    .Where(place => query.Matches(place.Name))
                    .Select(place => new BrowseRow($"location-{place.Id}", place.Name, new RecordLink.Location(place.Id))
                    {
                        Details = [Labels.Status(place.Type)],
                    });
                var reagents = stored
                    .Where(row => included is null || (row.StorageObjectServerId is { } at && included.Contains(at)))
                    .Select(row => new
                    {
                        Row = row,
                        Reagent = byClient.GetValueOrDefault(row.ReagentClientId ?? Guid.Empty) ?? byServer[row.ReagentServerId].FirstOrDefault(),
                    })
                    .Select(entry => new
                    {
                        entry.Row,
                        Name = entry.Row.ReagentName ?? entry.Reagent?.Name ?? "Unknown Reagent",
                        Unit = entry.Row.ReagentUnit ?? entry.Reagent?.Unit,
                    })
                    .Where(entry => query.Matches(entry.Name, entry.Row.Barcode, entry.Row.Notes, entry.Unit))
                    .OrderBy(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase)
                    .Select(entry => new BrowseRow(
                        entry.Row.ClientId.ToString(), entry.Name, new RecordLink.StoredReagent(entry.Row.ClientId))
                    {
                        Details =
                        [
                            .. tree.PathOf(entry.Row.StorageObjectServerId) is { Length: > 0 } path ? new[] { path } : [],
                            $"{Quantities.WithUnit(entry.Row.Quantity, entry.Unit)} (Current: {Quantities.WithUnit(entry.Row.CurrentQuantity, entry.Unit)})",
                            .. string.IsNullOrEmpty(entry.Row.Barcode) ? Array.Empty<string>() : [entry.Row.Barcode],
                        ],
                        Badges =
                        [
                            .. entry.Row.LowStockThreshold is { } low && entry.Row.CurrentQuantity <= low
                                ? new[] { new Badge("Low stock", BadgeTone.Caution) }
                                : [],
                            .. Source.SyncState(entry.Row.ServerId),
                        ],
                    });
                return new BrowseResult(
                    [.. places, .. reagents],
                    searches ? "No Matches" : location is null ? "No Storage Locations" : "Nothing Stored Here",
                    searches ? "" : location is null ? "Storage locations from your server appear here after a sync." : "")
                {
                    Edits = [.. EditsAt(location)],
                    Crumbs = [new Crumb("Storage", null), .. here.Select(place => new Crumb(place.Name, place.Id))],
                    ToggleLabel = location is null ? "" : "Include sub-locations",
                };
            },
            cancellationToken).ConfigureAwait(false);
    }

    private IEnumerable<EditOption> EditsAt(long? location)
    {
        if (location is { } id)
        {
            yield return new EditOption("Add Reagent", new RecordEdit.NewStoredReagent(id)) { IsPrimary = true };
        }

        if (Source.Sync is null)
        {
            yield break;
        }

        yield return new EditOption("New Location", new RecordEdit.NewLocation(location)) { IsPrimary = location is null };
        if (location is { } here)
        {
            yield return new EditOption("Edit Location", new RecordEdit.EditLocation(here));
            yield return new EditOption("Manage Access", new RecordEdit.ManageAccess(new RecordLink.Location(here)));
            yield return new EditOption("Share Link and QR Label", new RecordEdit.Share(new RecordLink.Location(here)));
            yield return new EditOption("Delete Location", new RecordEdit.DeleteLocation(here)) { IsDestructive = true };
        }
    }
}

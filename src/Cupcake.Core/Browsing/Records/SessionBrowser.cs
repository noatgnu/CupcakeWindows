using Cupcake.Core.Editing;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Browsing.Records;

public sealed class SessionBrowser(BrowseSource source) : RecordBrowser(source)
{
    private const int Mine = 1;
    private const int SharedWithMe = 2;

    public override string Name => "Sessions";

    public override string SearchHint => "Search sessions";

    public override RowList<BrowseFilter> Filters =>
        Source.Sync is null ? [] : [new BrowseFilter("Show", ["All", "My Sessions", "Shared With Me"])];

    public override RowList<EditOption> Edits => [new EditOption("New Session", new RecordEdit.NewSession()) { IsPrimary = true }];

    public override async Task<BrowseResult> ListAsync(BrowseQuery query, CancellationToken cancellationToken = default)
    {
        var rows = await Source.ReadAsync(
            async (context, viewer) =>
            {
                var sessions = await context.Sessions.OrderByDescending(row => row.CreatedAt).ToListAsync(cancellationToken).ConfigureAwait(false);
                var protocols = await context.Protocols
                    .Select(row => new { row.ClientId, row.ServerId, row.ProtocolTitle, IsMissing = row.MissingSince != null })
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);
                var titles = protocols.ToDictionary(row => row.ClientId, row => row.IsMissing ? $"{row.ProtocolTitle} (Missing)" : row.ProtocolTitle);
                var clientIds = protocols.Where(row => row.ServerId is not null).ToLookup(row => row.ServerId!.Value, row => row.ClientId);
                return sessions
                    .Where(row => query.Filter(0) switch
                    {
                        Mine => viewer.Owns(row.OwnerServerId),
                        SharedWithMe => !viewer.Owns(row.OwnerServerId),
                        _ => true,
                    })
                    .Select(row => new
                    {
                        Row = row,
                        Name = string.IsNullOrWhiteSpace(row.Name) ? "Untitled Session" : row.Name,
                        Protocols = string.Join(
                            ", ",
                            row.ProtocolServerIds.SelectMany(id => clientIds[id])
                                .Concat(row.ProtocolClientIds)
                                .Distinct()
                                .Where(titles.ContainsKey)
                                .Select(id => titles[id])),
                    })
                    .Where(entry => query.Matches(entry.Name, entry.Protocols))
                    .Select(entry => new BrowseRow(entry.Row.ClientId.ToString(), entry.Name, new RecordLink.Session(entry.Row.ClientId))
                    {
                        Details =
                        [
                            entry.Protocols.Length > 0 ? $"{Labels.Status(entry.Row.Status)} · {entry.Protocols}" : Labels.Status(entry.Row.Status),
                            Source.Moments.Relative(entry.Row.CreatedAt),
                        ],
                        Badges =
                        [
                            .. viewer.Role(entry.Row.OwnerServerId, entry.Row.EditorServerIds, entry.Row.ViewerServerIds),
                            .. Source.SyncState(entry.Row.ServerId),
                        ],
                    })
                    .ToList();
            },
            cancellationToken).ConfigureAwait(false);
        return new BrowseResult([.. rows], "No Sessions Yet", "Sessions from your server appear here after a sync.");
    }
}

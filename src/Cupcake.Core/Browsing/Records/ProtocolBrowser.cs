using Cupcake.Core.Editing;
using Cupcake.Core.Networking;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Browsing.Records;

public sealed class ProtocolBrowser(BrowseSource source) : RecordBrowser(source)
{
    private static readonly ProtocolFilter[] ServerFilters =
        [ProtocolFilter.Mine, ProtocolFilter.SharedWithMe, ProtocolFilter.Public, ProtocolFilter.Vaulted];

    private readonly Dictionary<ProtocolFilter, IReadOnlySet<long>> answers = [];

    public override string Name => "Protocols";

    public override string SearchHint => "Search protocols";

    public override RowList<EditOption> Edits =>
    [
        new EditOption("New Protocol", new RecordEdit.NewProtocol()) { IsPrimary = true },
        .. Source.Sync is null ? new EditOption[0] : [new EditOption("Import from protocols.io", new RecordEdit.ImportProtocol())],
    ];

    public override RowList<BrowseFilter> Filters =>
        Source.Sync is null ? [] : [new BrowseFilter("Show", ["All", "My Protocols", "Shared With Me", "Public", "Vaulted"])];

    public override async Task<BrowseResult> ListAsync(BrowseQuery query, CancellationToken cancellationToken = default)
    {
        IReadOnlySet<long>? included = null;
        var notice = "";
        if (query.Filter(0) is > 0 and var selected && Source.Sync is { } sync)
        {
            var filter = ServerFilters[selected - 1];
            if (query.Refetches || !answers.ContainsKey(filter))
            {
                try
                {
                    answers[filter] = await sync.Records.ProtocolIdsAsync(filter, cancellationToken).ConfigureAwait(false);
                }
                catch (ApiTransportException)
                {
                    notice = "The server works out this list, and it can't be reached right now.";
                }
            }

            included = answers.GetValueOrDefault(filter) ?? new HashSet<long>();
        }

        var rows = await Source.ReadAsync(
            async (context, viewer) =>
            {
                var protocols = await context.Protocols
                    .Where(row => row.MissingSince == null)
                    .OrderByDescending(row => row.CreatedAt)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);
                return protocols
                    .Where(row => (included is null || (row.ServerId is { } id && included.Contains(id))) && query.Matches(row.ProtocolTitle))
                    .Select(row => new BrowseRow(row.ClientId.ToString(), row.ProtocolTitle, new RecordLink.Protocol(row.ClientId))
                    {
                        Details = [Source.Moments.Relative(row.CreatedAt)],
                        Badges =
                        [
                            .. viewer.Role(row.OwnerServerId, row.EditorServerIds, row.ViewerServerIds),
                            .. Source.SyncState(row.ServerId),
                        ],
                    })
                    .ToList();
            },
            cancellationToken).ConfigureAwait(false);
        return new BrowseResult([.. rows], "No Protocols", "Protocols from your server appear here after a sync.") { Notice = notice };
    }
}

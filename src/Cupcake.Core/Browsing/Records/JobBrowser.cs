using Cupcake.Core.Editing;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Browsing.Records;

public sealed class JobBrowser(BrowseSource source) : RecordBrowser(source)
{
    private const int Assigned = 1;
    private static readonly string[] Statuses = ["draft", "submitted", "in_progress", "completed", "cancelled"];

    public override string Name => "Jobs";

    public override string SearchHint => "Search jobs";

    public override RowList<EditOption> Edits =>
    [
        new EditOption("New Job", new RecordEdit.NewJob()) { IsPrimary = true },
        new EditOption("Local SDRF Files", new RecordEdit.OpenSdrfDocuments()) { IsPrimary = true },
        new EditOption("My Favourites", new RecordEdit.OpenFavourites()),
        .. Source.Sync is null ? Array.Empty<EditOption>() : 
        [
            new EditOption("My Column Templates", new RecordEdit.OpenColumnTemplates()),
            new EditOption("Metadata Tables", new RecordEdit.OpenMetadataTables()),
            new EditOption("Lab Groups", new RecordEdit.OpenLabGroups()),
            new EditOption("Async Tasks", new RecordEdit.OpenServerTasks()),
        ],
    ];

    public override RowList<BrowseFilter> Filters =>
    [
        new BrowseFilter("Show", ["Personal", "Assigned"]),
        new BrowseFilter("Status", ["All", .. Statuses.Select(Labels.Status)]),
    ];

    public override async Task<BrowseResult> ListAsync(BrowseQuery query, CancellationToken cancellationToken = default)
    {
        var status = query.Filter(1) is > 0 and var index ? Statuses[index - 1] : null;
        var isAssigned = query.Filter(0) == Assigned;
        var rows = await Source.ReadAsync(
            async (context, viewer) =>
            {
                var jobs = await context.InstrumentJobs
                    .Where(row => status == null || row.Status == status)
                    .OrderByDescending(row => row.CreatedAt)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);
                var projects = await context.Projects
                    .ToDictionaryAsync(
                        row => row.ClientId,
                        row => row.MissingSince == null ? row.ProjectName : $"{row.ProjectName} (Missing)",
                        cancellationToken)
                    .ConfigureAwait(false);
                return jobs
                    .Where(row => isAssigned
                        ? (viewer.UserId is { } user && row.StaffServerIds.Contains(user))
                            || (row.LabGroupServerId is { } group && viewer.LabGroups.Contains(group) && row.Status != "draft")
                        : viewer.Owns(row.OwnerServerId))
                    .Where(row => query.Matches(Labels.JobName(row.JobName)))
                    .Select(row => new BrowseRow(row.ClientId.ToString(), Labels.JobName(row.JobName), new RecordLink.Job(row.ClientId))
                    {
                        Details =
                        [
                            row.ProjectClientId is { } project && projects.TryGetValue(project, out var name)
                                ? $"{Labels.Status(row.Status)} · {name}"
                                : Labels.Status(row.Status),
                            Source.Moments.Relative(row.CreatedAt),
                        ],
                        Badges = [.. Source.SyncState(row.ServerId)],
                    })
                    .ToList();
            },
            cancellationToken).ConfigureAwait(false);
        return new BrowseResult(
            [.. rows],
            "No Jobs",
            isAssigned ? "Jobs assigned to you or your lab groups appear here." : "Jobs you requested appear here after a sync.");
    }
}

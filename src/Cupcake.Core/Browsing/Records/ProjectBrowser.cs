using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Editing;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Browsing.Records;

public sealed class ProjectBrowser(BrowseSource source) : RecordBrowser(source)
{
    public override string Name => "Projects";

    public override string SearchHint => "Search projects";

    public override RowList<EditOption> Edits => [new EditOption("New Project", new RecordEdit.NewProject()) { IsPrimary = true }];

    public override async Task<BrowseResult> ListAsync(BrowseQuery query, CancellationToken cancellationToken = default)
    {
        var rows = await Source.ReadAsync(
            async (context, _) => (await context.Projects
                .Where(row => row.MissingSince == null)
                .OrderByDescending(row => row.CreatedAt)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
                .Where(row => query.Matches(row.ProjectName))
                .Select(row => new BrowseRow(row.ClientId.ToString(), row.ProjectName, new RecordLink.Project(row.ClientId))
                {
                    Details = HtmlReader.SingleLine(row.ProjectDescription) is { Length: > 0 } description ? [description] : [],
                    Badges = [.. Source.SyncState(row.ServerId)],
                })
                .ToList(),
            cancellationToken).ConfigureAwait(false);
        return new BrowseResult([.. rows], "No Projects", "Projects from your server appear here after a sync.");
    }
}

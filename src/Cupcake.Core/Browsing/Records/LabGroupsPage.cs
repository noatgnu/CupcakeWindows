using System.Globalization;
using Cupcake.Core.Editing;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Browsing.Records;

internal sealed class LabGroupsPage(BrowseSource source) : NotebookPage(source)
{
    public static string PathOf(CachedLabGroup group) => group.FullPathNames.Count == 0 ? group.Name : string.Join(" › ", group.FullPathNames);

    public override Task RefreshAsync(DetailChoices choices, bool includesNotes, CancellationToken cancellationToken = default) =>
        Source.OnServerAsync((_, services, running) => services.References.PullLabGroupsAsync(running), cancellationToken);

    private protected override async Task<DetailPage?> ReadAsync(
        NotebookContext context, Viewer viewer, DetailChoices choices, CancellationToken cancellationToken)
    {
        var groups = await context.LabGroups.ToListAsync(cancellationToken).ConfigureAwait(false);
        return new DetailPage(
            "Lab Groups",
            [
                new DetailSection("All Lab Groups", [.. groups.OrderByDescending(group => group.CreatedAt).ThenBy(group => group.Name).Select(Row)])
                {
                    EmptyMessage = "Create a lab group or accept an invitation to get started.",
                },
            ])
        {
            Edits =
            [
                new EditOption("New Lab Group", new RecordEdit.NewLabGroup()) { IsPrimary = true },
                new EditOption("Invitations", new RecordEdit.OpenLabGroupInvitations()) { IsPrimary = true },
            ],
        };
    }

    private static LinkItem Row(CachedLabGroup group) => new(PathOf(group), new RecordLink.LabGroup(group.ServerId))
    {
        Detail = string.Create(
            CultureInfo.InvariantCulture, $"{group.MemberCount} member{(group.MemberCount == 1 ? "" : "s")}{(group.IsCreator ? " · Creator" : "")}"),
    };
}

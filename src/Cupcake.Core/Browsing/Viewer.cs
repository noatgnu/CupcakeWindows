using Cupcake.Core.Notebooks;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Browsing;

internal sealed record Viewer(long? UserId, bool IsStaff, IReadOnlySet<long> LabGroups)
{
    public static async Task<Viewer> LoadAsync(NotebookContext context, CancellationToken cancellationToken)
    {
        var metadata = await context.InstanceMetadata.FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        var groups = await context.LabGroups
            .Where(group => group.IsMember)
            .Select(group => group.ServerId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return new Viewer(metadata?.CurrentUserId, metadata is { IsStaff: true }, groups.ToHashSet());
    }

    public bool Owns(long? owner) => owner is null || owner == UserId;

    public bool CanEdit(long? owner, IReadOnlyCollection<long> editors) =>
        IsStaff || UserId is not { } user || Owns(owner) || editors.Contains(user);

    public IEnumerable<Badge> Role(long? owner, IReadOnlyCollection<long> editors, IReadOnlyCollection<long> viewers)
    {
        if (UserId is not { } user || Owns(owner))
        {
            return [];
        }

        return [new Badge(editors.Contains(user) ? "Editor" : viewers.Contains(user) ? "Viewer" : "Group")];
    }
}

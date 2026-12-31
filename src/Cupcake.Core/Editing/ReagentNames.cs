using Cupcake.Core.Browsing;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Editing;

internal static class ReagentNames
{
    public static async Task<RowList<ReagentName>> KnownAsync(NotebookContext context, CancellationToken cancellationToken)
    {
        var rows = await context.Reagents
            .Where(row => row.MissingSince == null)
            .Select(row => new { row.Name, row.Unit })
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return [.. rows.Select(row => new ReagentName(row.Name, row.Unit)).OrderBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    public static async Task<Guid> ResolveAsync(NotebookContext context, ReagentName name, CancellationToken cancellationToken)
    {
        var rows = await context.Reagents
            .Where(row => row.MissingSince == null && row.Unit == name.Unit)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var match = rows
            .Where(row => string.Equals(row.Name, name.Name, StringComparison.OrdinalIgnoreCase))
            .MinBy(row => row.ServerId ?? long.MaxValue);
        if (match is null)
        {
            match = new CachedReagent { Name = name.Name, Unit = name.Unit };
            context.Add(match);
        }

        return match.ClientId;
    }
}

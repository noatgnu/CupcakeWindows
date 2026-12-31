using System.Globalization;
using Cupcake.Core.Browsing;
using Cupcake.Core.Notebooks;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Editing;

internal static class LabGroupOptions
{
    public const string None = "No lab groups on this computer.";

    public static async Task<RowList<FormOption>> LoadAsync(
        NotebookContext context, IReadOnlyCollection<long> selected, CancellationToken cancellationToken)
    {
        var rows = await context.LabGroups
            .OrderBy(row => row.Name)
            .Select(row => new { row.ServerId, row.Name })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return
        [
            .. rows.Select(row => new FormOption(row.ServerId.ToString(CultureInfo.InvariantCulture), row.Name)),
            .. selected.Except(rows.Select(row => row.ServerId))
                .Select(id => new FormOption(id.ToString(CultureInfo.InvariantCulture), "A lab group that isn't on this computer")),
        ];
    }

    public static RowList<string> Ids(IEnumerable<long> groups) => [.. groups.Select(id => id.ToString(CultureInfo.InvariantCulture))];

    public static List<long> ServerIds(RowList<string> ids) => [.. ids.Select(id => long.Parse(id, CultureInfo.InvariantCulture)).Order()];
}

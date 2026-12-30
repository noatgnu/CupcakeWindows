using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Browsing;

internal static class MetadataFields
{
    public static async Task<RowList<DetailItem>> LoadAsync(NotebookContext context, long? tableServerId, CancellationToken cancellationToken)
    {
        if (tableServerId is not { } table)
        {
            return [];
        }

        var columns = await context.MetadataColumns
            .Where(column => column.MetadataTableServerId == table && !column.Hidden)
            .OrderBy(column => column.ColumnPosition)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return [.. columns.Select(column => new FieldItem(column.DisplayName ?? column.Name, ValueOf(column)))];
    }

    private static string ValueOf(CachedMetadataColumn column) =>
        column.NotApplicable ? "Not applicable"
        : column.NotAvailable ? "Not available"
        : string.IsNullOrWhiteSpace(column.Value) ? "Empty"
        : column.Value;
}

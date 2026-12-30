using Cupcake.Core.Notebooks.Entities;

namespace Cupcake.Core.Browsing.Text;

public static class MetadataSummary
{
    public static int EmptyRequiredCells(IEnumerable<CachedMetadataColumn> columns, int sampleCount) => columns
        .Where(column => column is { Mandatory: true, Hidden: false, NotApplicable: false, NotAvailable: false })
        .Sum(column => EmptyCells(column, sampleCount));

    private static int EmptyCells(CachedMetadataColumn column, int sampleCount)
    {
        var isEmpty = string.IsNullOrWhiteSpace(column.Value);
        if (sampleCount <= 0)
        {
            return isEmpty ? 1 : 0;
        }

        var overrides = new Dictionary<int, bool>();
        foreach (var modifier in column.Modifiers)
        {
            foreach (var index in SampleIndexes.Read(modifier.Samples, sampleCount))
            {
                overrides.TryAdd(index, string.IsNullOrWhiteSpace(modifier.Value));
            }
        }

        return overrides.Count(entry => entry.Value) + (isEmpty ? sampleCount - overrides.Count : 0);
    }
}

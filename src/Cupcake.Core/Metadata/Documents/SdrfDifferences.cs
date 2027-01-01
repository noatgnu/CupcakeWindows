using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Sync;

namespace Cupcake.Core.Metadata.Documents;

public sealed record SdrfColumnDifference(string ColumnName, int Occurrence, IReadOnlyList<SampleValue> Samples)
{
    public MetadataColumnDto? In(IEnumerable<MetadataColumnDto> columns) => columns
        .Where(column => !column.StaffOnly && column.Name.Equals(ColumnName, StringComparison.OrdinalIgnoreCase))
        .OrderBy(column => column.ColumnPosition ?? 0)
        .ElementAtOrDefault(Occurrence - 1);
}

public static class SdrfDifferences
{
    public static IReadOnlyList<SdrfColumnDifference>? Between(string uploaded, SdrfDocument current)
    {
        var before = SdrfText.Read(uploaded, current.Name);
        if (before.SampleCount != current.SampleCount
            || !before.Columns.Select(column => column.Name).SequenceEqual(current.Columns.Select(column => column.Name.Trim()), StringComparer.OrdinalIgnoreCase))
        {
            return null;
        }

        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var differences = new List<SdrfColumnDifference>();
        foreach (var (old, column) in before.Columns.Zip(current.Columns))
        {
            seen[column.Name] = seen.GetValueOrDefault(column.Name) + 1;
            var samples = old.ValuesFor(current.SampleCount)
                .Zip(column.ValuesFor(current.SampleCount))
                .Select((values, index) => (values.First, values.Second, Sample: index + 1))
                .Where(value => value.First != value.Second)
                .Select(value => new SampleValue(value.Sample, value.Second))
                .ToList();
            if (samples.Count > 0)
            {
                differences.Add(new SdrfColumnDifference(column.Name, seen[column.Name], samples));
            }
        }

        return differences;
    }
}

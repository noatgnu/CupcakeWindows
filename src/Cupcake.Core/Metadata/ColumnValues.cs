using System.Globalization;
using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Notebooks.Entities;

namespace Cupcake.Core.Metadata;

public sealed record ValueGroup(string Value, IReadOnlyList<int> Samples);

public static class ColumnValues
{
    public const string NotApplicable = "not applicable";
    public const string NotAvailable = "not available";

    public static IReadOnlyList<string> BySample(CachedMetadataColumn column, int sampleCount)
    {
        var values = Enumerable.Repeat(DefaultOf(column), Math.Max(sampleCount, 0)).ToArray();
        var set = new HashSet<int>();
        foreach (var modifier in column.Modifiers)
        {
            foreach (var sample in SampleIndexes.Read(modifier.Samples, sampleCount).Where(set.Add))
            {
                values[sample - 1] = modifier.Value;
            }
        }

        return values;
    }

    public static IReadOnlyList<ValueGroup> Groups(CachedMetadataColumn column, int sampleCount) =>
    [
        .. BySample(column, sampleCount)
            .Select((value, index) => (value, Sample: index + 1))
            .GroupBy(entry => entry.value, entry => entry.Sample)
            .Select(group => new ValueGroup(group.Key, [.. group])),
    ];

    public static IReadOnlyList<int> SamplesWithoutOwnValue(CachedMetadataColumn column, int sampleCount) =>
        [.. Enumerable.Range(1, Math.Max(sampleCount, 0))
            .Except(column.Modifiers.SelectMany(modifier => SampleIndexes.Read(modifier.Samples, sampleCount)))];

    public static void SetDefault(CachedMetadataColumn column, string value)
    {
        column.Value = value;
        column.NotApplicable = value.Equals(NotApplicable, StringComparison.OrdinalIgnoreCase);
        column.NotAvailable = value.Equals(NotAvailable, StringComparison.OrdinalIgnoreCase);
    }

    public static void SetSamples(CachedMetadataColumn column, IReadOnlyCollection<int> samples, string value) =>
        SetSamples(column, samples.Distinct().ToDictionary(sample => sample, _ => value));

    public static void SetSamples(CachedMetadataColumn column, IReadOnlyDictionary<int, string> changes) => column.Modifiers =
    [
        .. column.Modifiers
            .SelectMany(modifier => SampleIndexes.Read(modifier.Samples, int.MaxValue)
                .Where(sample => !changes.ContainsKey(sample))
                .Select(sample => (modifier.Value, Sample: sample)))
            .Concat(changes.Select(change => (change.Value, Sample: change.Key)))
            .GroupBy(entry => entry.Value, entry => entry.Sample)
            .Select(group => new MetadataColumnModifier(Join(RangesOf(group), "-", ","), group.Key)),
    ];

    public static IReadOnlyList<MetadataColumnModifier> ModifiersFor(IReadOnlyDictionary<int, string> values) =>
    [
        .. values
            .GroupBy(entry => entry.Value, entry => entry.Key)
            .Select(group => new MetadataColumnModifier(Join(RangesOf(group), "-", ","), group.Key)),
    ];

    public static string DefaultOf(CachedMetadataColumn column) =>
        !string.IsNullOrEmpty(column.Value) ? column.Value
        : column.NotApplicable ? NotApplicable
        : column.NotAvailable ? NotAvailable
        : "";

    public static string Describe(IReadOnlyList<int> samples)
    {
        if (samples.Count == 0)
        {
            return "no samples";
        }

        var ranges = RangesOf(samples);
        var text = Join(ranges, " to ", ", ");
        return ranges is [var only] && only.First == only.Last ? $"sample {text}" : $"samples {text}";
    }

    private static string Join(IEnumerable<(int First, int Last)> ranges, string through, string separator) => string.Join(
        separator,
        ranges.Select(range => range.First == range.Last
            ? range.First.ToString(CultureInfo.InvariantCulture)
            : string.Create(CultureInfo.InvariantCulture, $"{range.First}{through}{range.Last}")));

    private static List<(int First, int Last)> RangesOf(IEnumerable<int> samples)
    {
        var ranges = new List<(int First, int Last)>();
        foreach (var sample in samples.Distinct().Order())
        {
            if (ranges.Count > 0 && ranges[^1].Last == sample - 1)
            {
                ranges[^1] = (ranges[^1].First, sample);
            }
            else
            {
                ranges.Add((sample, sample));
            }
        }

        return ranges;
    }
}

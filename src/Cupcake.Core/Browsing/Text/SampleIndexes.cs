using System.Globalization;

namespace Cupcake.Core.Browsing.Text;

public static class SampleIndexes
{
    public static bool TryRead(string text, int sampleCount, out IReadOnlyList<int> samples)
    {
        samples = [.. Read(text, sampleCount).Distinct().Order()];
        return text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).All(part =>
        {
            var bounds = part.Split('-', StringSplitOptions.TrimEntries);
            return bounds.Length <= 2
                && int.TryParse(bounds[0], NumberStyles.None, CultureInfo.InvariantCulture, out var first)
                && int.TryParse(bounds[^1], NumberStyles.None, CultureInfo.InvariantCulture, out var last)
                && first >= 1 && first <= last && last <= sampleCount;
        });
    }

    public static string Write(IEnumerable<int> samples)
    {
        var runs = new List<(int First, int Last)>();
        foreach (var sample in samples.Distinct().Order())
        {
            if (runs.Count > 0 && runs[^1].Last == sample - 1)
            {
                runs[^1] = (runs[^1].First, sample);
            }
            else
            {
                runs.Add((sample, sample));
            }
        }

        return string.Join(", ", runs.Select(run => run.First == run.Last
            ? run.First.ToString(CultureInfo.InvariantCulture)
            : string.Create(CultureInfo.InvariantCulture, $"{run.First}-{run.Last}")));
    }

    public static IEnumerable<int> Read(string samples, int sampleCount)
    {
        foreach (var part in samples.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var bounds = part.Split('-', StringSplitOptions.TrimEntries);
            if (bounds.Length > 2
                || !int.TryParse(bounds[0], NumberStyles.None, CultureInfo.InvariantCulture, out var first)
                || !int.TryParse(bounds[^1], NumberStyles.None, CultureInfo.InvariantCulture, out var last))
            {
                continue;
            }

            for (var index = Math.Max(first, 1); index <= Math.Min(last, sampleCount); index++)
            {
                yield return index;
            }
        }
    }
}

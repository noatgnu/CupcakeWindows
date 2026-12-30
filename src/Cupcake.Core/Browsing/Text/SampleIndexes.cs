using System.Globalization;

namespace Cupcake.Core.Browsing.Text;

public static class SampleIndexes
{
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

using System.Globalization;

namespace Cupcake.Core.Metadata.Sheets;

public sealed record SampleSeries(string Template, long Start, long Step, int Width)
{
    private const string Number = "{n}";

    public static SampleSeries From(string seed)
    {
        var text = seed.Trim();
        if (text.Length == 0)
        {
            return new SampleSeries($"sample {Number}", 1, 1, 0);
        }

        var prefix = text.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
        var digits = text[prefix.Length..];
        return digits.Length == 0
            ? new SampleSeries($"{text} {Number}", 1, 1, 0)
            : new SampleSeries(
                prefix + Number,
                int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var start) ? start : 1,
                1,
                digits.Length > 1 && digits[0] == '0' ? digits.Length : 0);
    }

    public string ValueAt(int offset)
    {
        var value = Start + (offset * Step);
        var digits = Math.Abs(value).ToString(CultureInfo.InvariantCulture);
        var number = value < 0 ? $"-{digits.PadLeft(Math.Max(Width - 1, 0), '0')}" : digits.PadLeft(Width, '0');
        return Template.Contains(Number, StringComparison.Ordinal) ? Template.Replace(Number, number, StringComparison.Ordinal) : Template + number;
    }
}

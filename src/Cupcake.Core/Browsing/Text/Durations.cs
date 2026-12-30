using System.Globalization;

namespace Cupcake.Core.Browsing.Text;

public static class Durations
{
    public static string Compact(int seconds)
    {
        var span = TimeSpan.FromSeconds(Math.Max(seconds, 0));
        string[] parts =
        [
            Part((int)span.TotalDays, "d"),
            Part(span.Hours, "h"),
            Part(span.Minutes, "m"),
            Part(span.Seconds, "s"),
        ];
        var text = string.Join(' ', parts.Where(part => part.Length > 0));
        return text.Length > 0 ? text : "0s";
    }

    public static string Clock(int seconds)
    {
        var span = TimeSpan.FromSeconds(Math.Max(seconds, 0));
        var hours = (int)span.TotalHours;
        return hours > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{hours}:{span.Minutes:00}:{span.Seconds:00}")
            : string.Create(CultureInfo.InvariantCulture, $"{span.Minutes:00}:{span.Seconds:00}");
    }

    private static string Part(int value, string unit) =>
        value > 0 ? string.Create(CultureInfo.InvariantCulture, $"{value}{unit}") : "";
}

using System.Globalization;

namespace Cupcake.Core.Browsing;

internal static class Labels
{
    public static string Status(string value) =>
        CultureInfo.InvariantCulture.TextInfo.ToTitleCase(value.Replace('_', ' ').ToLowerInvariant());

    public static string JobName(string? name) => string.IsNullOrWhiteSpace(name) ? "Untitled Job" : name;
}

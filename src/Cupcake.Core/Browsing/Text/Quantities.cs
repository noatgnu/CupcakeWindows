using System.Globalization;

namespace Cupcake.Core.Browsing.Text;

public static class Quantities
{
    public static string Format(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);

    public static string WithUnit(double value, string? unit) => $"{Format(value)} {unit}".TrimEnd();

    public static string Count(int count, string noun) => $"{count.ToString(CultureInfo.InvariantCulture)} {noun}{(count == 1 ? "" : "s")}";
}

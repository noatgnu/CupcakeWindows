using System.Globalization;
using Cupcake.Core.Networking;

namespace Cupcake.Core.Browsing.Text;

public sealed class Moments(TimeProvider clock, CultureInfo? culture = null)
{
    private static readonly TimeSpan RelativeLimit = TimeSpan.FromDays(7);
    private readonly CultureInfo culture = culture ?? CultureInfo.CurrentCulture;

    public DateTimeOffset Now => clock.GetUtcNow();

    public DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().Date);

    public string Relative(DateTimeOffset date)
    {
        var passed = Now - date;
        var size = passed.Duration();
        if (size >= RelativeLimit)
        {
            return Absolute(date);
        }

        if (size < TimeSpan.FromMinutes(1))
        {
            return "Just now";
        }

        var amount = size < TimeSpan.FromHours(1) ? Amount((int)size.TotalMinutes, "minute")
            : size < TimeSpan.FromDays(1) ? Amount((int)size.TotalHours, "hour")
            : Amount((int)size.TotalDays, "day");
        return passed > TimeSpan.Zero ? $"{amount} ago" : $"In {amount}";
    }

    public string Relative(string? value) => ApiDate.Parse(value) is { } date ? Relative(date) : value ?? "";

    public string Absolute(DateTimeOffset date)
    {
        var local = TimeZoneInfo.ConvertTime(date, clock.LocalTimeZone);
        return $"{local.ToString("d MMM yyyy", culture)}, {local.ToString("t", culture)}";
    }

    public string Absolute(string? value) => ApiDate.Parse(value) is { } date ? Absolute(date) : value ?? "";

    public string Day(string? value) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? day.ToString("d MMM yyyy", culture)
            : ApiDate.Parse(value) is { } date
                ? TimeZoneInfo.ConvertTime(date, clock.LocalTimeZone).ToString("d MMM yyyy", culture)
                : value ?? "";

    public string Range(string? start, string? end)
    {
        if (ApiDate.Parse(start) is not { } from)
        {
            return "No time set";
        }

        if (ApiDate.Parse(end) is not { } to)
        {
            return from <= Now ? $"{Absolute(from)} \u2013 In progress" : Absolute(from);
        }

        var first = TimeZoneInfo.ConvertTime(from, clock.LocalTimeZone);
        var last = TimeZoneInfo.ConvertTime(to, clock.LocalTimeZone);
        return $"{Absolute(from)} \u2013 {(first.Date == last.Date ? last.ToString("t", culture) : Absolute(to))}";
    }

    private static string Amount(int count, string unit) => $"{count} {unit}{(count == 1 ? "" : "s")}";
}

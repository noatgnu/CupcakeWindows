using System.Globalization;
using System.Text.RegularExpressions;

namespace Cupcake.Core.Networking.Metadata;

public sealed partial record ValidationIssue
{
    private const string SuggestionMarker = "→ Suggestion:";

    public required int Id { get; init; }

    public string? Schema { get; init; }

    public int? Row { get; init; }

    public string? Column { get; init; }

    public string? Value { get; init; }

    public required string Message { get; init; }

    public string? Code { get; init; }

    public string? Level { get; init; }

    public string? Suggestion { get; init; }

    public string? Location => (Row, Column) switch
    {
        ({ } row, { } column) => $"Row {row}, {column}",
        (null, { } column) => column,
        ({ } row, null) => $"Row {row}",
        _ => null,
    };

    public static ValidationIssue Parse(string raw, string? schema = null, int id = 0)
    {
        var pieces = raw.Split(SuggestionMarker, 2);
        var text = pieces[0].Trim();
        var suggestion = pieces.Length > 1 ? pieces[1].Trim() : null;
        if (schema is null && Take(SchemaPattern(), ref text) is { } schemaMatch)
        {
            schema = schemaMatch.Groups[1].Value;
        }

        string? row = null;
        string? column = null;
        if (Take(CellPattern(), ref text) is { } cell)
        {
            row = cell.Groups[1].Value;
            column = cell.Groups[2].Value;
        }
        else if (Take(ColumnPattern(), ref text) is { } columnOnly)
        {
            column = columnOnly.Groups[1].Value;
        }
        else if (Take(RowPattern(), ref text) is { } rowOnly)
        {
            row = rowOnly.Groups[1].Value;
        }

        var value = Take(ValuePattern(), ref text)?.Groups[1].Value;
        var level = Take(LevelPattern(), ref text)?.Groups[1].Value;
        var code = Take(CodePattern(), ref text)?.Groups[1].Value;
        var message = text.Trim();
        return new ValidationIssue
        {
            Id = id,
            Schema = schema,
            Row = int.TryParse(row, CultureInfo.InvariantCulture, out var number) ? number : null,
            Column = column,
            Value = value,
            Message = message.Length == 0 ? raw.Trim() : message,
            Code = code,
            Level = level,
            Suggestion = string.IsNullOrEmpty(suggestion) ? null : suggestion,
        };
    }

    private static Match? Take(Regex pattern, ref string text)
    {
        var match = pattern.Match(text);
        if (!match.Success)
        {
            return null;
        }

        text = text.Remove(match.Index, match.Length);
        return match;
    }

    [GeneratedRegex(@"^\[([a-z0-9][a-z0-9_-]*)\]\s+")]
    private static partial Regex SchemaPattern();

    [GeneratedRegex(@"^\[Row ([0-9]+), Column '(.*?)'\]\s*")]
    private static partial Regex CellPattern();

    [GeneratedRegex(@"^\[Column '(.*?)'\]\s*")]
    private static partial Regex ColumnPattern();

    [GeneratedRegex(@"^\[Row ([0-9]+)\]\s*")]
    private static partial Regex RowPattern();

    [GeneratedRegex("^Value: \"(.*?)\"\\s+")]
    private static partial Regex ValuePattern();

    [GeneratedRegex(@"\s*\[(ERROR|WARNING|INFO|CRITICAL|DEBUG)\]\z")]
    private static partial Regex LevelPattern();

    [GeneratedRegex(@"\s*\(([A-Z][A-Z0-9_]+)\)\z")]
    private static partial Regex CodePattern();
}

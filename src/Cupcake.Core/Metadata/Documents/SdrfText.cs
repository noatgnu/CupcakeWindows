using Cupcake.Core.Metadata.Sheets;

namespace Cupcake.Core.Metadata.Documents;

public static class SdrfText
{
    private const string TemplateHeader = "comment[sdrf template]";
    private const char ByteOrderMark = '\uFEFF';

    public static SdrfDocument Read(string text, string name)
    {
        var rows = TabbedText.Read(text.TrimStart(ByteOrderMark));
        if (rows.Count == 0)
        {
            return new SdrfDocument { Name = name, SampleCount = 0, Columns = [] };
        }

        var headers = rows[0].Select(header => header.Trim()).ToList();
        var samples = rows.Skip(1).Where(row => row.Any(value => !string.IsNullOrWhiteSpace(value))).ToList();
        var hinting = headers.FindIndex(header => header.Equals(TemplateHeader, StringComparison.OrdinalIgnoreCase));
        var hint = hinting < 0 ? null : samples.Select(row => ValueIn(row, hinting).Trim()).FirstOrDefault(value => value.Length > 0);
        var template = SdrfTemplates.Matching(hint);
        var known = template?.Columns
            .GroupBy(column => column.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
        return new SdrfDocument
        {
            Name = name,
            TemplateName = template?.Name ?? hint,
            SampleCount = samples.Count,
            LastColumnId = headers.Count,
            Columns =
            [
                .. headers.Select((header, index) =>
                    ((known?.GetValueOrDefault(header) is { } rules
                        ? SdrfColumn.From(rules, index + 1) with { Name = header }
                        : new SdrfColumn
                        {
                            Id = index + 1, Name = header, DisplayName = SdrfColumn.DisplayNameOf(header), Type = SdrfColumn.TypeOf(header),
                        }) with { Value = null }).WithValues([.. samples.Select(row => ValueIn(row, index))])),
            ],
        };
    }

    public static string Write(SdrfDocument document, string? tool = null)
    {
        if (document.Columns.Count == 0)
        {
            return "";
        }

        var values = document.Columns.Select(column => column.ValuesFor(document.SampleCount)).ToList();
        IReadOnlyList<IReadOnlyList<string>> rows =
        [
            [.. document.Columns.Select(column => column.Name)],
            .. Enumerable.Range(0, document.SampleCount).Select(sample => (IReadOnlyList<string>)[.. values.Select(column => column[sample])]),
        ];
        return $"{TabbedText.Write(tool is null ? rows : AnnotationTool.NameIn(rows, tool))}\n";
    }

    private static string ValueIn(IReadOnlyList<string> row, int column) => column < row.Count ? row[column] : "";
}

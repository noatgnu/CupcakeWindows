using System.Text;

namespace Cupcake.Core.Metadata.Sheets;

public static class TabbedText
{
    public static string Write(SheetTable table, SheetRange range)
    {
        var area = range.Within(table);
        return Write(area.Samples.Select(sample => area.Columns.Select(column => table.Columns[column].ValueAt(sample))));
    }

    public static string Write(IEnumerable<IEnumerable<string>> rows) =>
        string.Join('\n', rows.Select(row => string.Join('\t', row.Select(Quote))));

    public static IReadOnlyList<IReadOnlyList<string>> Read(string text)
    {
        var rows = new List<IReadOnlyList<string>>();
        var row = new List<string>();
        var cell = new StringBuilder();
        var isQuoted = false;
        var input = text.ReplaceLineEndings("\n");
        for (var index = 0; index < input.Length; index++)
        {
            var letter = input[index];
            if (isQuoted && letter == '"' && index + 1 < input.Length && input[index + 1] == '"')
            {
                cell.Append(letter);
                index++;
            }
            else if (isQuoted)
            {
                isQuoted = letter != '"';
                if (isQuoted)
                {
                    cell.Append(letter);
                }
            }
            else if (letter == '"' && cell.Length == 0)
            {
                isQuoted = true;
            }
            else if (letter is '\t' or '\n')
            {
                EndCell();
                if (letter == '\n')
                {
                    EndRow();
                }
            }
            else
            {
                cell.Append(letter);
            }
        }

        if (cell.Length > 0 || row.Count > 0)
        {
            EndCell();
            EndRow();
        }

        return rows;

        void EndCell()
        {
            row.Add(cell.ToString());
            cell.Clear();
        }

        void EndRow()
        {
            rows.Add([.. row]);
            row.Clear();
        }
    }

    private static string Quote(string value) =>
        value.AsSpan().ContainsAny("\t\r\n\"") ? $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : value;
}

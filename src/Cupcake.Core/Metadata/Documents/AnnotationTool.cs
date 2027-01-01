namespace Cupcake.Core.Metadata.Documents;

public static class AnnotationTool
{
    private const string Header = "comment[sdrf annotation tool]";
    private const string OlderHeader = "comment[tool metadata]";

    public static string Current { get; } = $"cupcake-windows v{typeof(AnnotationTool).Assembly.GetName().Version!.ToString(3)}";

    internal static IReadOnlyList<IReadOnlyList<string>> NameIn(IReadOnlyList<IReadOnlyList<string>> rows, string tool)
    {
        var headers = rows[0].Select(header => header.Trim()).ToList();
        var named = Enumerable.Range(0, headers.Count)
            .Where(index => Is(headers[index], Header) || Is(headers[index], OlderHeader))
            .ToList();
        if (named.Count > 0)
        {
            return
            [
                .. rows.Select((row, index) => (IReadOnlyList<string>)
                [
                    .. row.Select((value, column) => column == named[0] ? ValueAt(index) : value).Where((_, column) => !named.Skip(1).Contains(column)),
                ]),
            ];
        }

        var factor = headers.FindIndex(header => header.StartsWith("factor value[", StringComparison.OrdinalIgnoreCase));
        var position = factor < 0 ? headers.Count : factor;
        return [.. rows.Select((row, index) => (IReadOnlyList<string>)[.. row.Take(position), ValueAt(index), .. row.Skip(position)])];

        string ValueAt(int row) => row == 0 ? Header : tool;
    }

    private static bool Is(string header, string expected) => header.Equals(expected, StringComparison.OrdinalIgnoreCase);
}

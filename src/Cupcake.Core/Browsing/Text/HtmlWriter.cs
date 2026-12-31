using System.Globalization;
using System.Text;

namespace Cupcake.Core.Browsing.Text;

public static class HtmlWriter
{
    private static readonly (RunStyles Style, string Tag)[] Tags =
    [
        (RunStyles.Bold, "strong"),
        (RunStyles.Italic, "em"),
        (RunStyles.Underline, "u"),
        (RunStyles.Strikethrough, "s"),
        (RunStyles.Subscript, "sub"),
        (RunStyles.Superscript, "sup"),
    ];

    public static string Write(RichText text)
    {
        var html = new StringBuilder();
        var lists = new Stack<string>();
        foreach (var paragraph in text.Paragraphs.Where(paragraph => paragraph.Runs.Any(run => !string.IsNullOrWhiteSpace(run.Text))))
        {
            var depth = paragraph.Marker.Length == 0 ? 0 : paragraph.Indent + 1;
            var tag = char.IsAsciiDigit(paragraph.Marker.FirstOrDefault()) ? "ol" : "ul";
            while (lists.Count > depth || (lists.Count == depth && depth > 0 && lists.Peek() != tag))
            {
                html.Append("</li></").Append(lists.Pop()).Append('>');
            }

            if (depth > 0 && lists.Count == depth)
            {
                html.Append("</li><li>");
            }

            while (lists.Count < depth)
            {
                lists.Push(tag);
                html.Append('<').Append(tag).Append(lists.Count == depth ? StartOf(paragraph.Marker) : "").Append("><li>");
            }

            var block = depth > 0 ? "" : paragraph.IsHeading ? "h3" : "p";
            html.Append(block.Length > 0 ? $"<{block}>" : "");
            foreach (var run in paragraph.Runs)
            {
                AppendRun(html, run);
            }

            html.Append(block.Length > 0 ? $"</{block}>" : "");
        }

        while (lists.TryPop(out var open))
        {
            html.Append("</li></").Append(open).Append('>');
        }

        return html.ToString();
    }

    private static string StartOf(string marker) =>
        int.TryParse(marker.TrimEnd(' ', '.'), NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number != 1
            ? string.Create(CultureInfo.InvariantCulture, $" start=\"{number}\"")
            : "";

    private static void AppendRun(StringBuilder html, RichRun run)
    {
        var tags = Tags.Where(tag => run.Styles.HasFlag(tag.Style)).Select(tag => tag.Tag).ToList();
        html.Append(run.Link is null ? "" : $"<a href=\"{Encode(run.Link)}\">");
        tags.ForEach(tag => html.Append('<').Append(tag).Append('>'));
        html.Append(Encode(run.Text));
        tags.Reverse();
        tags.ForEach(tag => html.Append("</").Append(tag).Append('>'));
        html.Append(run.Link is null ? "" : "</a>");
    }

    private static string Encode(string text) => text
        .Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal)
        .Replace("\"", "&quot;", StringComparison.Ordinal);
}

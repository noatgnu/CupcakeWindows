using System.Globalization;
using System.Net;
using System.Text;

namespace Cupcake.Core.Browsing.Text;

public sealed class HtmlReader
{
    private const int MaximumIndent = 6;
    private readonly string html;
    private readonly List<RichParagraph> paragraphs = [];
    private readonly List<RichRun> runs = [];
    private readonly Stack<(string Tag, RunStyles Style)> styles = new();
    private readonly Stack<string?> links = new();
    private readonly Stack<int?> lists = new();
    private readonly bool keepsLineBreaks;
    private string marker = "";
    private bool heading;
    private bool spacePending;

    private HtmlReader(string html)
    {
        this.html = html;
        keepsLineBreaks = !HasMarkup(html);
    }

    public static RichText Read(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return RichText.Empty;
        }

        var reader = new HtmlReader(html);
        reader.Read();
        return new RichText([.. reader.paragraphs]);
    }

    public static string PlainText(string? html) => Read(html).PlainText;

    public static string SingleLine(string? html) => Read(html).SingleLine;

    private static bool HasMarkup(string text)
    {
        for (var index = text.IndexOf('<', StringComparison.Ordinal); index >= 0; index = text.IndexOf('<', index + 1))
        {
            if (IsMarkup(text, index))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsMarkup(string text, int index) =>
        index + 1 < text.Length
        && (char.IsAsciiLetter(text[index + 1])
            || text[index + 1] is '!' or '?'
            || (text[index + 1] == '/' && index + 2 < text.Length && char.IsAsciiLetter(text[index + 2])))
        && text.IndexOf('>', index) >= 0;

    private static RunStyles StyleOf(string tag) => tag switch
    {
        "b" or "strong" or "th" => RunStyles.Bold,
        "i" or "em" => RunStyles.Italic,
        "u" or "ins" => RunStyles.Underline,
        "s" or "del" or "strike" => RunStyles.Strikethrough,
        "sub" => RunStyles.Subscript,
        "sup" => RunStyles.Superscript,
        _ => RunStyles.None,
    };

    private static bool IsBlock(string tag) => tag is "p" or "div" or "ul" or "ol" or "li" or "table" or "tr" or "blockquote" or "pre"
        or "section" or "article" or "figure" or "h1" or "h2" or "h3" or "h4" or "h5" or "h6" or "hr";

    private static bool IsHeading(string tag) => tag.Length == 2 && tag[0] == 'h' && char.IsAsciiDigit(tag[1]);

    private static int StartIn(string attributes)
    {
        const string Name = " start=\"";
        var index = attributes.IndexOf(Name, StringComparison.OrdinalIgnoreCase);
        var value = index < 0 ? "" : attributes[(index + Name.Length)..];
        return int.TryParse(value.Split('"')[0], NumberStyles.None, CultureInfo.InvariantCulture, out var start) ? start : 1;
    }

    private static string? LinkIn(string attributes)
    {
        var index = attributes.IndexOf("href", StringComparison.OrdinalIgnoreCase);
        var equals = index < 0 ? -1 : attributes.IndexOf('=', index);
        if (equals < 0)
        {
            return null;
        }

        var value = attributes[(equals + 1)..].TrimStart();
        var quote = value.Length > 0 && value[0] is '"' or '\'' ? value[0] : ' ';
        value = quote == ' ' ? value : value[1..];
        var end = value.IndexOf(quote);
        var link = WebUtility.HtmlDecode(end < 0 ? value.TrimEnd('/') : value[..end]);
        return Uri.TryCreate(link, UriKind.Absolute, out var url) && (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps)
            ? url.AbsoluteUri
            : null;
    }

    private void Read()
    {
        var position = 0;
        while (position < html.Length)
        {
            var next = html.IndexOf('<', position);
            while (next >= 0 && !IsMarkup(html, next))
            {
                next = html.IndexOf('<', next + 1);
            }

            if (next < 0)
            {
                AddText(html[position..]);
                break;
            }

            AddText(html[position..next]);
            position = ReadTag(next);
        }

        EndParagraph();
    }

    private int ReadTag(int start)
    {
        if (string.CompareOrdinal(html, start, "<!--", 0, 4) == 0)
        {
            var closed = html.IndexOf("-->", start + 4, StringComparison.Ordinal);
            return closed < 0 ? html.Length : closed + 3;
        }

        var end = html.IndexOf('>', start);
        var isClosing = html[start + 1] == '/';
        var nameStart = isClosing ? start + 2 : start + 1;
        var nameEnd = nameStart;
        while (nameEnd < end && char.IsAsciiLetterOrDigit(html[nameEnd]))
        {
            nameEnd++;
        }

        var tag = html[nameStart..nameEnd].ToLowerInvariant();
        if (!isClosing && tag is "head" or "style" or "script" or "title")
        {
            var closed = html.IndexOf($"</{tag}", end, StringComparison.OrdinalIgnoreCase);
            var after = closed < 0 ? -1 : html.IndexOf('>', closed);
            return after < 0 ? html.Length : after + 1;
        }

        if (isClosing)
        {
            Close(tag);
        }
        else
        {
            Open(tag, html[nameEnd..end]);
        }

        return end + 1;
    }

    private void Open(string tag, string attributes)
    {
        if (IsBlock(tag))
        {
            EndParagraph();
        }

        switch (tag)
        {
            case "br":
                EndParagraph();
                break;
            case "ul":
                lists.Push(null);
                break;
            case "ol":
                lists.Push(StartIn(attributes) - 1);
                break;
            case "li":
                StartListItem();
                break;
            case "td" or "th" when runs.Count > 0:
                Append("\t");
                break;
            case "a":
                links.Push(LinkIn(attributes));
                break;
        }

        heading |= IsHeading(tag);
        if (StyleOf(tag) is not RunStyles.None and var style)
        {
            styles.Push((tag, style));
        }
    }

    private void Close(string tag)
    {
        if (IsBlock(tag))
        {
            EndParagraph();
        }

        if (tag is "ul" or "ol")
        {
            lists.TryPop(out _);
        }
        else if (tag == "a")
        {
            links.TryPop(out _);
        }
        else if (styles.Any(style => style.Tag == tag))
        {
            var kept = new Stack<(string, RunStyles)>();
            while (styles.Pop() is var style && style.Tag != tag)
            {
                kept.Push(style);
            }

            foreach (var style in kept)
            {
                styles.Push(style);
            }
        }
    }

    private void StartListItem()
    {
        marker = "\u2022 ";
        if (lists.TryPeek(out var number) && number is { } last)
        {
            lists.Pop();
            lists.Push(last + 1);
            marker = string.Create(CultureInfo.InvariantCulture, $"{last + 1}. ");
        }
    }

    private void AddText(string source)
    {
        var text = WebUtility.HtmlDecode(source);
        if (keepsLineBreaks)
        {
            foreach (var line in text.ReplaceLineEndings("\n").Split('\n'))
            {
                Append(line);
                EndParagraph();
            }

            return;
        }

        var collapsed = new StringBuilder();
        foreach (var character in text)
        {
            if (character is ' ' or '\n' or '\r' or '\t')
            {
                spacePending = true;
                continue;
            }

            if (spacePending && (collapsed.Length > 0 || runs.Count > 0))
            {
                collapsed.Append(' ');
            }

            spacePending = false;
            collapsed.Append(character);
        }

        if (spacePending && collapsed.Length > 0)
        {
            collapsed.Append(' ');
            spacePending = false;
        }

        Append(collapsed.ToString());
    }

    private void Append(string text)
    {
        if (text.Length == 0)
        {
            return;
        }

        var style = styles.Aggregate(RunStyles.None, (all, open) => all | open.Style);
        var link = links.TryPeek(out var target) ? target : null;
        if (runs.Count > 0 && runs[^1] is var last && last.Styles == style && last.Link == link)
        {
            runs[^1] = last with { Text = last.Text + text };
        }
        else
        {
            runs.Add(new RichRun(text, style, link));
        }
    }

    private void EndParagraph()
    {
        if (runs.Count > 0)
        {
            runs[^1] = runs[^1] with { Text = runs[^1].Text.TrimEnd() };
            if (runs[^1].Text.Length == 0)
            {
                runs.RemoveAt(runs.Count - 1);
            }
        }

        if (runs.Any(run => !string.IsNullOrWhiteSpace(run.Text)))
        {
            var indent = Math.Min(Math.Max(lists.Count - 1, 0), MaximumIndent);
            paragraphs.Add(new RichParagraph([.. runs], indent, marker, heading));
            marker = "";
        }

        runs.Clear();
        heading = false;
        spacePending = false;
    }
}

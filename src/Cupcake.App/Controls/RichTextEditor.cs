using System.Globalization;
using Cupcake.Core.Browsing;
using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Editing;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Cupcake.App.Controls;

public sealed partial class RichTextEditor : UserControl
{
    private const double EditorHeight = 140;
    private const double EditorMaximum = 320;
    private const float ListIndent = 18;
    private const float HeadingScale = 1.3f;
    private const string BulletMarker = "\u2022 ";
    private readonly RichEditBox box = new() { MinHeight = EditorHeight, MaxHeight = EditorMaximum, TextWrapping = TextWrapping.Wrap };
    private readonly string html;
    private readonly float bodySize;
    private readonly RichText original;

    public RichTextEditor(RichTextField field)
    {
        html = field.Html;
        IsTabStop = false;
        box.ClipboardCopyFormat = RichEditClipboardFormat.PlainText;
        AutomationProperties.SetAutomationId(box, "RichText");
        AutomationProperties.SetName(box, field.Label);
        bodySize = box.Document.GetDefaultCharacterFormat().Size;
        Load(HtmlReader.Read(html));
        original = Read();
        var tools = new WrapPanel { Spacing = 4 };
        AddTool(tools, "\uE8DD", "Bold", () => Format(format => format.Bold = FormatEffect.Toggle));
        AddTool(tools, "\uE8DB", "Italic", () => Format(format => format.Italic = FormatEffect.Toggle));
        AddTool(tools, "\uE8DC", "Underline", () => Format(format =>
            format.Underline = format.Underline == UnderlineType.Single ? UnderlineType.None : UnderlineType.Single));
        AddTool(tools, "\uE8FD", "Bulleted list", () => ToggleList(MarkerType.Bullet));
        AddTool(tools, "\uE9D5", "Numbered list", () => ToggleList(MarkerType.Arabic));
        if (field.TokensMessage.Length > 0)
        {
            tools.Children.Add(CreateTokens(field.Tokens, field.TokensMessage));
        }

        Content = new StackPanel { Spacing = 4, Children = { new TextBlock { Text = field.Label }, tools, box } };
    }

    public string Html => Read() is var text && text == original ? html : HtmlWriter.Write(text);

    private static MarkerType MarkerOf(RichParagraph paragraph) =>
        paragraph.Marker.Length == 0 ? MarkerType.None : paragraph.Marker == BulletMarker ? MarkerType.Bullet : MarkerType.Arabic;

    private static int NumberOf(string marker) =>
        int.TryParse(marker.TrimEnd(' ', '.'), NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 1;

    private static void SetList(ITextParagraphFormat format, MarkerType type, int start, int level)
    {
        format.ListType = type;
        if (type == MarkerType.None)
        {
            format.SetIndents(0, 0, 0);
            return;
        }

        format.ListStart = start;
        format.ListStyle = type == MarkerType.Arabic ? MarkerStyle.Period : MarkerStyle.Plain;
        format.ListTab = ListIndent;
        format.SetIndents(-ListIndent, ListIndent * (level + 1), 0);
    }

    private static void AddTool(WrapPanel tools, string glyph, string label, Action run)
    {
        var button = new Button { Content = new FontIcon { FontSize = 14, Glyph = glyph }, AllowFocusOnInteraction = false };
        AutomationProperties.SetAutomationId(button, "FormatButton");
        AutomationProperties.SetName(button, label);
        ToolTipService.SetToolTip(button, label);
        button.Click += (_, _) => run();
        tools.Children.Add(button);
    }

    private DropDownButton CreateTokens(RowList<FormOption> tokens, string message)
    {
        var menu = new MenuFlyout();
        foreach (var token in tokens)
        {
            var item = new MenuFlyoutItem { Text = token.Label };
            AutomationProperties.SetAutomationId(item, "TokenItem");
            item.Click += (_, _) => box.Document.Selection.TypeText(token.Id);
            menu.Items.Add(item);
        }

        if (tokens.Count == 0)
        {
            menu.Items.Add(new MenuFlyoutItem { Text = message, IsEnabled = false });
        }

        var button = new DropDownButton { Content = "Insert Reagent", Flyout = menu, AllowFocusOnInteraction = false };
        AutomationProperties.SetAutomationId(button, "InsertReagentButton");
        return button;
    }

    private void Format(Action<ITextCharacterFormat> change) => change(box.Document.Selection.CharacterFormat);

    private void ToggleList(MarkerType type)
    {
        var format = box.Document.Selection.ParagraphFormat;
        SetList(format, format.ListType == type ? MarkerType.None : type, 1, 0);
    }

    private void Load(RichText text)
    {
        var document = box.Document;
        document.SetText(TextSetOptions.None, string.Join('\r', text.Paragraphs.Select(
            paragraph => string.Concat(paragraph.Runs.Select(run => run.Text)))));
        var position = 0;
        var links = new List<(int Start, int End, string Link)>();
        foreach (var paragraph in text.Paragraphs)
        {
            var start = position;
            foreach (var run in paragraph.Runs)
            {
                var format = document.GetRange(position, position + run.Text.Length).CharacterFormat;
                format.Size = paragraph.IsHeading ? bodySize * HeadingScale : bodySize;
                format.Bold = On(run, RunStyles.Bold);
                format.Italic = On(run, RunStyles.Italic);
                format.Strikethrough = On(run, RunStyles.Strikethrough);
                format.Subscript = On(run, RunStyles.Subscript);
                if (run.Styles.HasFlag(RunStyles.Superscript))
                {
                    format.Superscript = FormatEffect.On;
                }

                format.Underline = run.Styles.HasFlag(RunStyles.Underline) ? UnderlineType.Single : UnderlineType.None;
                if (run.Link is { } link)
                {
                    links.Add((position, position + run.Text.Length, link));
                }

                position += run.Text.Length;
            }

            SetList(document.GetRange(start, position).ParagraphFormat, MarkerOf(paragraph), NumberOf(paragraph.Marker), paragraph.Indent);
            position++;
        }

        links.Reverse();
        foreach (var (start, end, link) in links)
        {
            document.GetRange(start, end).Link = $"\"{link}\"";
        }

        document.ClearUndoRedoHistory();
    }

    private static FormatEffect On(RichRun run, RunStyles style) => run.Styles.HasFlag(style) ? FormatEffect.On : FormatEffect.Off;

    private RichText Read()
    {
        var paragraphs = new List<RichParagraph>();
        var numbers = new Dictionary<int, int>();
        var document = box.Document;
        var end = document.GetRange(0, TextConstants.MaxUnitCount).EndPosition;
        var range = document.GetRange(0, 0);
        for (var position = 0; position < end; position = range.EndPosition)
        {
            range.SetRange(position, position);
            range.Expand(TextRangeUnit.Paragraph);
            if (range.EndPosition <= position)
            {
                break;
            }

            var runs = ReadRuns(position, range.EndPosition, out var isHeading);
            if (runs.Count == 0)
            {
                continue;
            }

            var format = range.ParagraphFormat;
            var isList = format.ListType is not (MarkerType.None or MarkerType.Undefined);
            var level = isList ? Math.Max((int)Math.Round(format.LeftIndent / ListIndent) - 1, 0) : 0;
            foreach (var deeper in numbers.Keys.Where(key => key > level || !isList).ToList())
            {
                numbers.Remove(deeper);
            }

            var marker = "";
            if (isList && format.ListType == MarkerType.Bullet)
            {
                numbers.Remove(level);
                marker = BulletMarker;
            }
            else if (isList)
            {
                numbers[level] = numbers.TryGetValue(level, out var last) ? last + 1 : Math.Max(format.ListStart, 1);
                marker = string.Create(CultureInfo.InvariantCulture, $"{numbers[level]}. ");
            }

            paragraphs.Add(new RichParagraph(runs, level, marker, isHeading));
        }

        return new RichText([.. paragraphs]);
    }

    private RowList<RichRun> ReadRuns(int start, int end, out bool isHeading)
    {
        var runs = new List<RichRun>();
        isHeading = false;
        var range = box.Document.GetRange(start, start);
        for (var position = start; position < end; position = range.EndPosition)
        {
            range.SetRange(position, position);
            range.Expand(TextRangeUnit.CharacterFormat);
            range.SetRange(position, Math.Min(range.EndPosition, end));
            if (range.EndPosition <= position)
            {
                break;
            }

            var format = range.CharacterFormat;
            range.GetText(TextGetOptions.NoHidden, out var text);
            text = text.TrimEnd('\r', '\n').Replace('\v', ' ');
            if (text.Length == 0 || format.Hidden == FormatEffect.On)
            {
                continue;
            }

            isHeading |= format.Size > bodySize;
            var link = range.Link.Trim('"');
            var styles = StyleIf(format.Bold, RunStyles.Bold) | StyleIf(format.Italic, RunStyles.Italic)
                | StyleIf(format.Strikethrough, RunStyles.Strikethrough) | StyleIf(format.Subscript, RunStyles.Subscript)
                | StyleIf(format.Superscript, RunStyles.Superscript)
                | (link.Length == 0 && format.Underline is not (UnderlineType.None or UnderlineType.Undefined) ? RunStyles.Underline : RunStyles.None);
            if (runs.Count > 0 && runs[^1] is var last && last.Styles == styles && (last.Link ?? "") == link)
            {
                runs[^1] = last with { Text = last.Text + text };
            }
            else
            {
                runs.Add(new RichRun(text, styles, link.Length > 0 ? link : null));
            }
        }

        return runs.Any(run => !string.IsNullOrWhiteSpace(run.Text)) ? [.. runs] : [];
    }

    private static RunStyles StyleIf(FormatEffect effect, RunStyles style) => effect == FormatEffect.On ? style : RunStyles.None;
}

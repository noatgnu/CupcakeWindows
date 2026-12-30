using Cupcake.Core.Browsing.Text;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using Windows.UI.Text;

namespace Cupcake.App.Controls;

public sealed partial class RichTextView : UserControl
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(RichText), typeof(RichTextView), new PropertyMetadata(null, (view, _) => ((RichTextView)view).Update()));

    private const double IndentWidth = 20;
    private const char TokenPadding = '\u00A0';

    public RichTextView()
    {
        IsTabStop = false;
    }

    public RichText? Text
    {
        get => (RichText?)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    private static TextBlock Build(RichParagraph paragraph)
    {
        var block = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true,
            Margin = new Thickness(paragraph.Indent * IndentWidth, 0, 0, 0),
            FontWeight = paragraph.IsHeading ? FontWeights.SemiBold : FontWeights.Normal,
        };
        var length = paragraph.Marker.Length;
        if (length > 0)
        {
            block.Inlines.Add(new Run { Text = paragraph.Marker });
        }

        foreach (var run in paragraph.Runs)
        {
            var text = run.Token == TokenKind.None ? run.DisplayText : $"{TokenPadding}{run.Text}{TokenPadding}";
            block.Inlines.Add(Inline(run, text));
            if (run.Token != TokenKind.None)
            {
                var (background, foreground) = Colors(run.Token);
                var highlight = new TextHighlighter
                {
                    Background = new SolidColorBrush(background),
                    Foreground = new SolidColorBrush(foreground),
                };
                highlight.Ranges.Add(new TextRange { StartIndex = length, Length = text.Length });
                block.TextHighlighters.Add(highlight);
            }

            length += text.Length;
        }

        return block;
    }

    private static Inline Inline(RichRun run, string text)
    {
        var inline = new Run { Text = text };
        if (run.Styles.HasFlag(RunStyles.Bold) || run.Token != TokenKind.None)
        {
            inline.FontWeight = FontWeights.SemiBold;
        }

        if (run.Styles.HasFlag(RunStyles.Italic))
        {
            inline.FontStyle = FontStyle.Italic;
        }

        inline.TextDecorations =
            (run.Styles.HasFlag(RunStyles.Underline) ? TextDecorations.Underline : TextDecorations.None)
            | (run.Styles.HasFlag(RunStyles.Strikethrough) ? TextDecorations.Strikethrough : TextDecorations.None);
        if (run.Link is null)
        {
            return inline;
        }

        var link = new Hyperlink { NavigateUri = new Uri(run.Link) };
        link.Inlines.Add(inline);
        return link;
    }

    private static (Color Background, Color Foreground) Colors(TokenKind token) => token switch
    {
        TokenKind.Quantity => (Rgb(0xcfe2ff), Rgb(0x052c65)),
        TokenKind.ScaledQuantity => (Rgb(0xf8d7da), Rgb(0x58151c)),
        TokenKind.Name => (Rgb(0xcff4fc), Rgb(0x055160)),
        TokenKind.Unit => (Rgb(0xfff3cd), Rgb(0x664d03)),
        _ => (Rgb(0xe2e3e5), Rgb(0x41464b)),
    };

    private static Color Rgb(int value) => ColorHelper.FromArgb(255, (byte)(value >> 16), (byte)(value >> 8), (byte)value);

    private void Update()
    {
        var panel = new StackPanel { Spacing = 4 };
        foreach (var paragraph in Text?.Paragraphs ?? [])
        {
            panel.Children.Add(Build(paragraph));
        }

        Content = panel;
        Visibility = Text is { IsEmpty: false } ? Visibility.Visible : Visibility.Collapsed;
    }
}

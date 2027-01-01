using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;

namespace Cupcake.App.Controls;

public sealed partial class PreviewPanel : UserControl
{
    private const double ListHeight = 200;
    private readonly TextBlock summary = new() { TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel lines = new() { Spacing = 8 };
    private readonly ScrollViewer list;

    public PreviewPanel()
    {
        IsTabStop = false;
        list = new ScrollViewer { MaxHeight = ListHeight, Content = lines };
        AutomationProperties.SetAutomationId(summary, "PreviewSummary");
        AutomationProperties.SetLiveSetting(summary, AutomationLiveSetting.Polite);
        Content = new StackPanel { Spacing = 8, Children = { summary, list } };
    }

    public void Show(FormPreview preview)
    {
        summary.Text = preview.Summary;
        summary.Visibility = preview.Summary.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        lines.Children.Clear();
        foreach (var line in preview.Lines)
        {
            lines.Children.Add(Create(line));
        }

        list.Visibility = preview.Lines.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static TextBlock Create(PreviewLine line)
    {
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap, Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"] };
        text.Inlines.Add(new Run { Text = line.Title, FontWeight = FontWeights.SemiBold });
        if (line.IsHeading)
        {
            text.Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"];
        }

        if (line.Detail.Length > 0)
        {
            text.Inlines.Add(new LineBreak());
            text.Inlines.Add(new Run { Text = line.Detail });
        }

        if (line.Note.Length > 0)
        {
            var note = new Run { Text = line.Note };
            if (line.Tone == BadgeTone.Critical)
            {
                note.Foreground = (Brush)Application.Current.Resources["SystemFillColorCriticalBrush"];
            }

            text.Inlines.Add(new LineBreak());
            text.Inlines.Add(note);
        }

        return text;
    }
}

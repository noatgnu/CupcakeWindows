using Cupcake.Core.Editing;
using Cupcake.Core.Metadata.Sheets;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Cupcake.App.Controls;

public sealed partial class SheetHeader : UserControl
{
    private readonly TextBlock title = new() { TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap };
    private readonly TextBlock detail = new() { TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap, Opacity = 0.75 };
    private readonly EditBar edits = new() { VerticalAlignment = VerticalAlignment.Center };

    public SheetHeader()
    {
        IsTabStop = false;
        title.Style = detail.Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"];
        title.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        AutomationProperties.SetAutomationId(title, "SheetColumn");
        edits.Chosen += option => Chosen?.Invoke(option);
        Grid.SetColumn(edits, 1);
        Content = new Grid
        {
            Padding = new Thickness(8, 0, 4, 0),
            ColumnSpacing = 4,
            ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto } },
            Children =
            {
                new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { title, detail } },
                edits,
            },
        };
    }

    public event Action<EditOption>? Chosen;

    public void Show(SheetColumn column)
    {
        title.Text = column.Title;
        var marks = new[]
        {
            (column.IsMandatory, "Required"), (column.IsStaffOnly, "Staff only"), (column.IsReadOnly, "Read only"), (column.IsHidden, "Hidden"),
        }.Where(mark => mark.Item1).Select(mark => mark.Item2);
        detail.Text = string.Join(" · ", marks.Prepend(column.Type));
        ToolTipService.SetToolTip(title, $"{column.Title}\n{detail.Text}");
        edits.Subject = column.Title;
        edits.Edits = column.Edits;
    }
}

public sealed partial class SheetLabel : UserControl
{
    private readonly TextBlock text = new()
    {
        Margin = new Thickness(10, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap,
        Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
    };

    public SheetLabel()
    {
        IsTabStop = false;
        AutomationProperties.SetAutomationId(text, "SheetSample");
        Content = text;
    }

    public string Text
    {
        set
        {
            text.Text = value;
            ToolTipService.SetToolTip(text, value);
        }
    }
}

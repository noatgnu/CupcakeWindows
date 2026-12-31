using Cupcake.Core.Browsing.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Cupcake.App.Controls;

public sealed partial class HistoryList : UserControl
{
    private readonly StackPanel rows = new() { Spacing = 4 };
    private readonly Action<int> remove;

    public HistoryList(Action<int> remove)
    {
        this.remove = remove;
        IsTabStop = false;
        Content = rows;
        Show([]);
    }

    public void Show(IReadOnlyList<Calculation> history)
    {
        rows.Children.Clear();
        rows.Children.Add(new TextBlock
        {
            Text = history.Count == 0 ? "Calculations you make are listed here and saved with the note." : $"History ({history.Count})",
            Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"], TextWrapping = TextWrapping.Wrap,
        });
        for (var index = history.Count - 1; index >= 0; index--)
        {
            var row = index;
            var button = new Button { Content = new FontIcon { FontSize = 12, Glyph = "\uE74D" } };
            AutomationProperties.SetName(button, $"Remove {history[row].Text}");
            button.Click += (_, _) => remove(row);
            var text = new TextBlock { Text = history[row].Text, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(text, 1);
            rows.Children.Add(new Grid
            {
                ColumnSpacing = 8,
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                },
                Children = { button, text },
            });
        }
    }
}

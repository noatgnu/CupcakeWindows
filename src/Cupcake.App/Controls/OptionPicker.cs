using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;

namespace Cupcake.App.Controls;

public sealed partial class OptionPicker : UserControl
{
    private const int SearchableCount = 8;
    private const double ListHeight = 200;
    private static readonly DataTemplate Detailed = (DataTemplate)XamlReader.Load(
        """
        <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
            <StackPanel Padding="0,6">
                <TextBlock Text="{Binding Label}" TextWrapping="Wrap" />
                <TextBlock Text="{Binding Detail}" TextWrapping="Wrap" MaxLines="3" TextTrimming="CharacterEllipsis" Style="{ThemeResource CaptionTextBlockStyle}" Foreground="{ThemeResource TextFillColorSecondaryBrush}" />
            </StackPanel>
        </DataTemplate>
        """);
    private readonly RowList<FormOption> options;
    private readonly HashSet<string> chosen;
    private readonly Action<RowList<string>> changed;
    private readonly ListView list;
    private bool isFiltering;

    public OptionPicker(
        string label,
        RowList<FormOption> options,
        IReadOnlyList<string> selected,
        bool allowsMany,
        string emptyMessage,
        Action<RowList<string>> changed)
    {
        this.options = options;
        this.changed = changed;
        IsTabStop = false;
        chosen = [.. selected];
        list = new ListView
        {
            MaxHeight = ListHeight,
            SelectionMode = allowsMany ? ListViewSelectionMode.Multiple : ListViewSelectionMode.Single,
        };
        if (options.Any(option => option.Detail.Length > 0))
        {
            list.ItemTemplate = Detailed;
        }
        else
        {
            list.DisplayMemberPath = nameof(FormOption.Label);
        }

        AutomationProperties.SetName(list, label);
        AutomationProperties.SetAutomationId(list, "OptionList");
        var panel = new StackPanel { Spacing = 4, Children = { new TextBlock { Text = label } } };
        if (options.Count > SearchableCount)
        {
            var search = new TextBox { PlaceholderText = "Search" };
            AutomationProperties.SetName(search, $"Search {label}");
            AutomationProperties.SetAutomationId(search, "OptionSearch");
            search.TextChanged += (_, _) => Filter(search.Text.Trim());
            panel.Children.Add(search);
        }

        panel.Children.Add(options.Count > 0
            ? list
            : new TextBlock
            {
                Text = emptyMessage, TextWrapping = TextWrapping.Wrap,
                Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
            });
        Content = panel;
        Filter("");
        list.SelectionChanged += OnSelectionChanged;
    }

    private void Filter(string search)
    {
        isFiltering = true;
        var shown = options.Where(option => option.Label.Contains(search, StringComparison.CurrentCultureIgnoreCase)
            || option.Detail.Contains(search, StringComparison.CurrentCultureIgnoreCase)).ToList();
        list.ItemsSource = shown;
        foreach (var option in shown.Where(option => chosen.Contains(option.Id)))
        {
            if (list.SelectionMode == ListViewSelectionMode.Single)
            {
                list.SelectedItem = option;
            }
            else
            {
                list.SelectedItems.Add(option);
            }
        }

        isFiltering = false;
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (isFiltering)
        {
            return;
        }

        if (list.SelectionMode == ListViewSelectionMode.Single)
        {
            chosen.Clear();
        }

        foreach (var option in e.RemovedItems.OfType<FormOption>())
        {
            chosen.Remove(option.Id);
        }

        foreach (var option in e.AddedItems.OfType<FormOption>())
        {
            chosen.Add(option.Id);
        }

        changed([.. options.Select(option => option.Id).Where(chosen.Contains)]);
    }
}

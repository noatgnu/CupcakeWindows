using Cupcake.Core.Editing;
using Cupcake.Core.Networking.Metadata;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Cupcake.App.Controls;

public sealed partial class ColumnMappingList : UserControl
{
    private readonly Action<ColumnOverrideMapping> changed;
    private readonly List<ColumnOverrideChoice> choices;
    private readonly List<ComboBox> pickers = [];
    private ColumnOverrideMapping mapping;
    private bool isShowing;

    public ColumnMappingList(ColumnMappingField field, Action<ColumnOverrideMapping> changed)
    {
        mapping = field.Mapping;
        this.changed = changed;
        IsTabStop = false;
        choices =
        [
            .. mapping.TableColumns.Select(column => new ColumnOverrideChoice.Existing(column.ColumnId)),
            new ColumnOverrideChoice.CreateNew(),
            new ColumnOverrideChoice.Ignore(),
        ];
        var labels = choices.Select(mapping.Label).ToList();
        var panel = new StackPanel { Spacing = 12 };
        foreach (var header in mapping.Headers)
        {
            var picker = new ComboBox { Header = header.Header, ItemsSource = labels, HorizontalAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetName(picker, header.Header);
            AutomationProperties.SetAutomationId(picker, $"ColumnTarget{header.FileColIndex}");
            picker.SelectionChanged += (_, _) => Choose(header.FileColIndex, picker.SelectedIndex);
            pickers.Add(picker);
            panel.Children.Add(picker);
        }

        Content = panel;
        Show();
    }

    private void Choose(int fileColumn, int choice)
    {
        if (isShowing || choice < 0)
        {
            return;
        }

        mapping = mapping.With(fileColumn, choices[choice]);
        Show();
        changed(mapping);
    }

    private void Show()
    {
        isShowing = true;
        for (var index = 0; index < pickers.Count; index++)
        {
            pickers[index].SelectedIndex = choices.IndexOf(mapping.Choice(mapping.Headers[index].FileColIndex));
        }

        isShowing = false;
    }
}

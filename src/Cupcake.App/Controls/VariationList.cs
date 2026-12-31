using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Cupcake.App.Controls;

public sealed partial class VariationList : UserControl
{
    private readonly RowList<FormOption> columns;
    private readonly Action<RowList<AutofillVariation>> changed;
    private readonly StackPanel rows = new() { Spacing = 16 };

    public VariationList(VariationsField field, Action<RowList<AutofillVariation>> changed)
    {
        columns = field.Columns;
        this.changed = changed;
        IsTabStop = false;
        var add = new Button { Content = "Add Variation" };
        AutomationProperties.SetAutomationId(add, "AddVariation");
        add.Click += (_, _) => Add();
        Content = new StackPanel { Spacing = 8, Children = { new TextBlock { Text = field.Label }, rows, add } };
    }

    private void Add()
    {
        var row = new VariationRow(columns, Report);
        row.Removed += () =>
        {
            rows.Children.Remove(row);
            Report();
        };
        rows.Children.Add(row);
        Report();
    }

    private void Report() => changed([.. rows.Children.OfType<VariationRow>().Select(row => row.Variation)]);
}

public sealed partial class VariationRow : UserControl
{
    private readonly ComboBox column;
    private readonly ComboBox kind;
    private readonly NumberBox start = Number("Start", 1);
    private readonly NumberBox end = Number("End", 10);
    private readonly NumberBox step = Number("Step", 1);
    private readonly NumberBox count = Number("Count", 10);
    private readonly TextBox list = Text("Values, separated by commas", "", "VariationValues");
    private readonly TextBox pattern = Text("Pattern (use {i})", "{i}", "VariationPattern");

    public VariationRow(RowList<FormOption> columns, Action changed)
    {
        IsTabStop = false;
        column = new ComboBox
        {
            Header = "Column", ItemsSource = columns, DisplayMemberPath = nameof(FormOption.Label), HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        kind = new ComboBox { Header = "Type", ItemsSource = Enum.GetNames<VariationKind>(), SelectedIndex = 0 };
        AutomationProperties.SetAutomationId(column, "VariationColumn");
        AutomationProperties.SetAutomationId(kind, "VariationKind");
        var remove = new Button { Content = "Remove" };
        AutomationProperties.SetAutomationId(remove, "RemoveVariation");
        remove.Click += (_, _) => Removed?.Invoke();
        Content = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                column, kind, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { start, end, step } }, list, pattern, count, remove,
            },
        };
        ShowKind();
        column.SelectionChanged += (_, _) => changed();
        kind.SelectionChanged += (_, _) =>
        {
            ShowKind();
            changed();
        };
        foreach (var number in new[] { start, end, step, count })
        {
            number.ValueChanged += (_, _) => changed();
        }

        list.TextChanged += (_, _) => changed();
        pattern.TextChanged += (_, _) => changed();
    }

    public event Action? Removed;

    public AutofillVariation Variation => new((column.SelectedItem as FormOption)?.Id ?? "", (VariationKind)kind.SelectedIndex)
    {
        Start = Read(start), End = Read(end), Step = Read(step), Count = Read(count), Values = list.Text, Pattern = pattern.Text,
    };

    private static double? Read(NumberBox box) => double.IsFinite(box.Value) ? box.Value : null;

    private static NumberBox Number(string label, double value)
    {
        var box = new NumberBox { Header = label, Value = value };
        AutomationProperties.SetAutomationId(box, $"Variation{label}");
        return box;
    }

    private static TextBox Text(string label, string value, string id)
    {
        var box = new TextBox { Header = label, Text = value };
        AutomationProperties.SetAutomationId(box, id);
        return box;
    }

    private void ShowKind()
    {
        var shown = (VariationKind)kind.SelectedIndex;
        ((FrameworkElement)start.Parent ?? start).Visibility = VisibleFor(VariationKind.Range);
        list.Visibility = VisibleFor(VariationKind.List);
        pattern.Visibility = count.Visibility = VisibleFor(VariationKind.Pattern);

        Visibility VisibleFor(VariationKind wanted) => shown == wanted ? Visibility.Visible : Visibility.Collapsed;
    }
}

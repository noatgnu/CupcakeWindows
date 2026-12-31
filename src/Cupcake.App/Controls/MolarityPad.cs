using System.Globalization;
using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Cupcake.App.Controls;

public sealed partial class MolarityPad : UserControl
{
    private readonly MolarityCalculator calculator = new(TimeProvider.System);
    private readonly RowList<ReagentWeight> reagents;
    private readonly Action<string?> changed;
    private readonly StackPanel inputs = new() { Spacing = 8 };
    private readonly Dictionary<string, TextBox> boxes = [];
    private readonly TextBlock problem = new() { TextWrapping = TextWrapping.Wrap };
    private readonly HistoryList history;

    public MolarityPad(RowList<ReagentWeight> reagents, Action<string?> changed)
    {
        this.reagents = reagents;
        this.changed = changed;
        IsTabStop = false;
        history = new HistoryList(index =>
        {
            calculator.Remove(index);
            Update();
        });
        var mode = new ComboBox
        {
            Header = "Calculation", ItemsSource = MolarityCalculator.Modes.Select(choice => choice.Label).ToList(), SelectedIndex = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        AutomationProperties.SetAutomationId(mode, "MolarityMode");
        mode.SelectionChanged += (_, _) =>
        {
            calculator.Mode = MolarityCalculator.Modes[mode.SelectedIndex];
            ShowInputs();
        };
        var calculate = new Button { Content = "Calculate" };
        AutomationProperties.SetAutomationId(calculate, "MolarityCalculate");
        calculate.Click += (_, _) => Calculate();
        var clear = new Button { Content = "Clear Values" };
        clear.Click += (_, _) =>
        {
            calculator.Clear();
            ShowInputs();
            Update();
        };
        AutomationProperties.SetAutomationId(problem, "CalculatorProblem");
        Content = new StackPanel
        {
            Spacing = 12,
            Children =
            {
                mode, inputs, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { calculate, clear } }, problem, history,
            },
        };
        ShowInputs();
        Update();
    }

    private static string Write(double? value) => value?.ToString(CultureInfo.CurrentCulture) ?? "";

    private static double? Read(string text) => double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out var value) ? value : null;

    private void ShowInputs()
    {
        inputs.Children.Clear();
        boxes.Clear();
        foreach (var quantity in MolarityCalculator.Quantities.Where(quantity => calculator.Mode.Inputs.Contains(quantity.Id)))
        {
            var box = new TextBox { Header = quantity.Label, Text = Write(calculator.ValueOf(quantity.Id)), MinWidth = 260 };
            AutomationProperties.SetAutomationId(box, $"Molarity-{quantity.Id}");
            boxes[quantity.Id] = box;
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { box } };
            if (quantity.Units.Count > 0)
            {
                row.Children.Add(CreateUnits(quantity, "Unit"));
            }

            inputs.Children.Add(row);
        }

        if (calculator.Mode.ResultUnit.Length > 0)
        {
            inputs.Children.Add(CreateUnits(MolarityCalculator.Quantities.Single(quantity => quantity.Id == calculator.Mode.ResultUnit), "Result unit"));
        }

        if (reagents.Count > 0 && boxes.ContainsKey(MolarityCalculator.MolecularWeight))
        {
            inputs.Children.Add(CreateLookup());
        }
    }

    private ComboBox CreateUnits(MolarityQuantity quantity, string label)
    {
        var units = new ComboBox { Header = label, ItemsSource = quantity.Units, SelectedItem = calculator.UnitOf(quantity.Id), MinWidth = 88 };
        AutomationProperties.SetName(units, $"{quantity.Label}, {label}");
        units.SelectionChanged += (_, _) => calculator.SetUnit(quantity.Id, (string)units.SelectedItem);
        return units;
    }

    private AutoSuggestBox CreateLookup()
    {
        var lookup = new AutoSuggestBox { Header = "Look up a molecular weight", PlaceholderText = "Search stored reagents" };
        lookup.TextChanged += (_, change) =>
        {
            if (change.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
            {
                lookup.ItemsSource = lookup.Text.Trim().Length == 0
                    ? null
                    : reagents.Where(reagent => reagent.Name.Contains(lookup.Text.Trim(), StringComparison.CurrentCultureIgnoreCase))
                        .Select(Describe)
                        .ToList();
            }
        };
        lookup.SuggestionChosen += (_, choice) =>
        {
            if (reagents.FirstOrDefault(reagent => Describe(reagent) == (string)choice.SelectedItem) is { } reagent)
            {
                boxes[MolarityCalculator.MolecularWeight].Text = Write(reagent.MolecularWeight);
            }
        };
        return lookup;

        static string Describe(ReagentWeight reagent) => $"{reagent.Name} ({reagent.MolecularWeight.ToString("0.##", CultureInfo.CurrentCulture)} g/mol)";
    }

    private void Calculate()
    {
        foreach (var (quantity, box) in boxes)
        {
            var value = Read(box.Text);
            if (value is null && box.Text.Trim().Length > 0)
            {
                Report($"{box.Header} isn't a number.");
                return;
            }

            calculator.SetValue(quantity, value);
        }

        calculator.Calculate();
        foreach (var (quantity, box) in boxes)
        {
            box.Text = Write(calculator.ValueOf(quantity));
        }

        Update();
    }

    private void Update()
    {
        Report(calculator.Problem);
        history.Show(calculator.History);
        changed(calculator.Json);
    }

    private void Report(string message)
    {
        problem.Text = message;
        problem.Visibility = Show.IfText(message);
    }
}

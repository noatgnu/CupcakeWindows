using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Cupcake.App.Controls;

public sealed partial class ReagentPicker : UserControl
{
    private const int SuggestionCount = 10;
    private const double UnitWidth = 120;
    private readonly AutoSuggestBox name;
    private readonly ComboBox unit = new() { Header = "Unit", MinWidth = UnitWidth, PlaceholderText = "Choose" };

    public ReagentPicker(string label, RowList<ReagentName> known)
    {
        IsTabStop = false;
        name = new AutoSuggestBox { Header = label, PlaceholderText = "Name of a new or existing reagent" };
        AutomationProperties.SetAutomationId(name, "ReagentName");
        AutomationProperties.SetAutomationId(unit, "ReagentUnit");
        foreach (var option in ReagentName.Units)
        {
            unit.Items.Add(option);
        }

        name.TextChanged += (_, change) =>
        {
            if (change.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
            {
                name.ItemsSource = known
                    .Where(reagent => reagent.Name.Contains(name.Text.Trim(), StringComparison.CurrentCultureIgnoreCase))
                    .Take(SuggestionCount)
                    .ToList();
            }
        };
        name.TextMemberPath = nameof(ReagentName.Name);
        name.SuggestionChosen += (_, chosen) => ChooseUnit(((ReagentName)chosen.SelectedItem).Unit);
        var row = new Grid
        {
            ColumnSpacing = 8,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
            },
            Children = { name, unit },
        };
        Grid.SetColumn(unit, 1);
        Content = row;
    }

    public ReagentName Reagent => new(TypedText.Of(name).Trim(), unit.SelectedItem as string ?? "");

    private void ChooseUnit(string chosen)
    {
        if (!unit.Items.Contains(chosen))
        {
            unit.Items.Add(chosen);
        }

        unit.SelectedItem = chosen;
    }
}

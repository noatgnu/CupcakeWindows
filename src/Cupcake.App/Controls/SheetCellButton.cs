using Cupcake.Core.Metadata.Sheets;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Cupcake.App.Controls;

public sealed partial class SheetCellButton : Button
{
    private string state = "Plain";
    private string selection = "Unselected";

    public SheetCellButton()
    {
        AutomationProperties.SetAutomationId(this, "SheetCell");
    }

    public SheetPosition Position { get; private set; }

    public void Show(SheetPosition position, SheetColumn column, SheetRange? range)
    {
        Position = position;
        var cell = column.Cells[position.Sample - 1];
        var isEmpty = string.IsNullOrWhiteSpace(cell.Value);
        Content = isEmpty ? "-" : cell.Value.ReplaceLineEndings(" ");
        state = cell.State is CellState.Filled or CellState.Empty ? "Plain" : cell.State.ToString();
        AutomationProperties.SetName(this, $"{column.Title}, sample {position.Sample}, {(isEmpty ? "empty" : cell.Value)}, {cell.StateLabel}");
        AutomationProperties.SetHelpText(this, cell.Problem ?? (column.CanEdit ? "Opens the value editor" : "Locked"));
        ToolTipService.SetToolTip(this, cell.Problem is { } problem ? $"{cell.Value}\n{problem}" : isEmpty ? null : cell.Value);
        Select(range);
    }

    public void Select(SheetRange? range)
    {
        selection = range?.Focus == Position ? "Focused" : range?.Contains(Position) == true ? "InRange" : "Unselected";
        Refresh();
    }

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        Refresh();
    }

    private void Refresh()
    {
        VisualStateManager.GoToState(this, state, false);
        VisualStateManager.GoToState(this, selection, false);
    }
}

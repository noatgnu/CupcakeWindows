using System.ComponentModel;
using Cupcake.App.ViewModels;
using Cupcake.Core.Editing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace Cupcake.App.Controls;

public sealed partial class SheetBar : UserControl
{
    public static readonly DependencyProperty SheetProperty = DependencyProperty.Register(
        nameof(Sheet), typeof(SheetViewModel), typeof(SheetBar), new PropertyMetadata(null, (view, change) =>
            ((SheetBar)view).OnSheetChanged((SheetViewModel?)change.OldValue)));

    public static readonly DependencyProperty ShowsGridProperty = DependencyProperty.Register(
        nameof(ShowsGrid), typeof(bool), typeof(SheetBar), new PropertyMetadata(false, (view, _) => ((SheetBar)view).Update()));

    public static readonly DependencyProperty SearchProperty = DependencyProperty.Register(
        nameof(Search), typeof(string), typeof(SheetBar), new PropertyMetadata("", (view, _) => ((SheetBar)view).ShowSearch()));

    private readonly TextBox search = new() { Width = 180, PlaceholderText = "Find a column" };
    private readonly ToggleButton selecting = new() { Content = "Select Range", Padding = Compact };
    private readonly Button fillDown;
    private readonly Button fillSeries;
    private readonly Button clear;
    private readonly Button copy;
    private readonly Button paste;
    private readonly Button replace;
    private readonly Button undo;
    private readonly Button redo;
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly InfoBar problem = new() { Severity = InfoBarSeverity.Error };

    public SheetBar()
    {
        IsTabStop = false;
        fillDown = Create("Fill Down", async sheet => await sheet.FillDownAsync());
        fillSeries = Create("Fill Series", sheet => Open(sheet.FillSeries(), "Fill Series"));
        clear = Create("Clear", async sheet => await sheet.ClearAsync());
        copy = Create("Copy", SheetClipboard.Copy);
        paste = Create("Paste", async sheet => Open(sheet.Paste(await SheetClipboard.ReadAsync()), "Paste"));
        replace = Create("Find & Replace", sheet => Open(sheet.Replace(inWholeTable: !ShowsGrid), "Find & Replace"));
        undo = Create("Undo", async sheet => await sheet.UndoAsync());
        redo = Create("Redo", async sheet => await sheet.RedoAsync());
        AutomationProperties.SetName(search, "Find a column");
        AutomationProperties.SetAutomationId(search, "ColumnSearch");
        AutomationProperties.SetAutomationId(selecting, "SelectRangeButton");
        AutomationProperties.SetAutomationId(status, "SheetStatus");
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        AutomationProperties.SetAutomationId(problem, "SheetProblem");
        search.TextChanged += (_, _) => Search = search.Text;
        selecting.Click += (_, _) => Sheet?.IsSelecting = selecting.IsChecked == true;
        problem.Closed += (_, _) => Sheet?.Problem = "";
        Content = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                new WrapPanel { Spacing = 8, Children = { search, selecting, fillDown, fillSeries, clear, copy, paste, replace, undo, redo } },
                status,
                problem,
            },
        };
        Update();
    }

    public event Action<EditOption>? Chosen;

    public SheetViewModel? Sheet
    {
        get => (SheetViewModel?)GetValue(SheetProperty);
        set => SetValue(SheetProperty, value);
    }

    public bool ShowsGrid
    {
        get => (bool)GetValue(ShowsGridProperty);
        set => SetValue(ShowsGridProperty, value);
    }

    public string Search
    {
        get => (string)GetValue(SearchProperty);
        set => SetValue(SearchProperty, value);
    }

    private static Thickness Compact => new(10, 5, 10, 6);

    private Button Create(string label, Action<SheetViewModel> run)
    {
        var button = new Button { Content = label, Padding = Compact };
        AutomationProperties.SetAutomationId(button, $"Sheet{label.Replace(" ", "", StringComparison.Ordinal).Replace("&", "And", StringComparison.Ordinal)}");
        button.Click += (_, _) =>
        {
            if (Sheet is { } sheet)
            {
                run(sheet);
            }
        };
        return button;
    }

    private void Open(RecordEdit? edit, string label)
    {
        if (edit is not null)
        {
            Chosen?.Invoke(new EditOption(label, edit));
        }
    }

    private void ShowSearch()
    {
        if (search.Text != Search)
        {
            search.Text = Search;
        }
    }

    private void OnSheetChanged(SheetViewModel? before)
    {
        before?.PropertyChanged -= OnChanged;
        Sheet?.PropertyChanged += OnChanged;
        Update();
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs change) => Update();

    private void Update()
    {
        Visibility = Sheet?.Table is null ? Visibility.Collapsed : Visibility.Visible;
        if (Sheet is not { Table: { } table } sheet)
        {
            return;
        }

        var inGrid = ShowsGrid ? Visibility.Visible : Visibility.Collapsed;
        var whenEditable = table.CanEdit ? Visibility.Visible : Visibility.Collapsed;
        selecting.Visibility = inGrid;
        selecting.IsChecked = sheet.IsSelecting;
        foreach (var button in new[] { fillDown, fillSeries, clear })
        {
            button.Visibility = table.CanEdit ? inGrid : Visibility.Collapsed;
            button.IsEnabled = sheet.CanEditRange;
        }

        copy.IsEnabled = sheet.HasCells;
        foreach (var button in new[] { paste, replace, undo, redo })
        {
            button.Visibility = whenEditable;
        }

        paste.IsEnabled = sheet.CanEdit;
        replace.IsEnabled = sheet.CanEdit;
        undo.IsEnabled = sheet.CanUndo;
        redo.IsEnabled = sheet.CanRedo;
        Explain(undo, sheet.UndoLabel);
        Explain(redo, sheet.RedoLabel);
        status.Text = sheet.Status;
        status.Visibility = sheet.Status.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        problem.Message = sheet.Problem;
        problem.IsOpen = sheet.Problem.Length > 0;
    }

    private static void Explain(Button button, string label)
    {
        AutomationProperties.SetName(button, label);
        ToolTipService.SetToolTip(button, label);
    }
}

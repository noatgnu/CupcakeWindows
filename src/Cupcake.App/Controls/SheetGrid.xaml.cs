using System.ComponentModel;
using Cupcake.App.ViewModels;
using Cupcake.Core.Editing;
using Cupcake.Core.Metadata.Sheets;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.System;
using Windows.UI.Core;

namespace Cupcake.App.Controls;

public sealed partial class SheetGrid : UserControl
{
    public static readonly DependencyProperty SheetProperty = DependencyProperty.Register(
        nameof(Sheet), typeof(SheetViewModel), typeof(SheetGrid), new PropertyMetadata(null, (view, change) =>
            ((SheetGrid)view).OnSheetChanged((SheetViewModel?)change.OldValue)));

    private const double CellWidth = 156;
    private const double CellHeight = 44;
    private readonly VisibleItems<SheetPosition, SheetCellButton> cells;
    private readonly VisibleItems<int, SheetHeader> headers;
    private readonly VisibleItems<int, SheetLabel> labels;
    private readonly TranslateTransform headerOffset = new();
    private readonly TranslateTransform labelOffset = new();
    private bool movesFocus;

    public SheetGrid()
    {
        InitializeComponent();
        cells = new VisibleItems<SheetPosition, SheetCellButton>(Cells, CreateCell, ShowCell);
        headers = new VisibleItems<int, SheetHeader>(Headers, CreateHeader, (view, column) =>
        {
            Canvas.SetLeft(view, column * CellWidth);
            view.RenderTransform = headerOffset;
            view.Show(Sheet!.Table!.Columns[column]);
        });
        labels = new VisibleItems<int, SheetLabel>(Labels, () => new SheetLabel { Height = CellHeight, Width = Labels.ActualWidth }, (view, sample) =>
        {
            Canvas.SetTop(view, (sample - 1) * CellHeight);
            view.RenderTransform = labelOffset;
            view.Text = Sheet!.Table!.Samples[sample - 1];
        });
        PreviewKeyDown += OnKey;
    }

    public event Action<EditOption>? Chosen;

    public SheetViewModel? Sheet
    {
        get => (SheetViewModel?)GetValue(SheetProperty);
        set => SetValue(SheetProperty, value);
    }

    private static bool IsHeld(VirtualKey key) => InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);

    private SheetCellButton CreateCell()
    {
        var cell = new SheetCellButton { Width = CellWidth, Height = CellHeight };
        cell.Click += (_, _) => Press(cell.Position, extends: Sheet?.IsSelecting == true || IsHeld(VirtualKey.Shift));
        cell.GotFocus += (_, _) =>
        {
            if (Sheet is { } sheet && cell.FocusState != FocusState.Pointer && sheet.Range?.Focus != cell.Position
                && ReferenceEquals(FocusManager.GetFocusedElement(XamlRoot), cell))
            {
                sheet.Select(new SheetRange(cell.Position));
            }
        };
        return cell;
    }

    private SheetHeader CreateHeader()
    {
        var header = new SheetHeader { Width = CellWidth, Height = Headers.ActualHeight };
        header.Chosen += option => Chosen?.Invoke(option);
        return header;
    }

    private void ShowCell(SheetCellButton cell, SheetPosition position)
    {
        Canvas.SetLeft(cell, position.Column * CellWidth);
        Canvas.SetTop(cell, (position.Sample - 1) * CellHeight);
        cell.Show(position, Sheet!.Table!.Columns[position.Column], Sheet.Range);
    }

    private void OnSheetChanged(SheetViewModel? before)
    {
        before?.PropertyChanged -= OnChanged;
        Sheet?.PropertyChanged += OnChanged;
        Scroller.ChangeView(0, 0, null, disableAnimation: true);
        Update(refreshes: true);
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs change)
    {
        if (change.PropertyName == nameof(SheetViewModel.Table))
        {
            Update(refreshes: true);
        }
        else if (change.PropertyName == nameof(SheetViewModel.Range))
        {
            Update(refreshes: false);
            foreach (var cell in cells.Views)
            {
                cell.Select(Sheet?.Range);
            }

            if (movesFocus && Sheet?.Range is { } range)
            {
                FocusCell(range.Focus);
            }
        }
    }

    private void Update(bool refreshes)
    {
        var table = Sheet?.Table;
        var hasCells = Sheet?.HasCells == true;
        Frame.Visibility = hasCells ? Visibility.Visible : Visibility.Collapsed;
        EmptyText.Text = hasCells ? "" : table?.EmptyMessage ?? "";
        if (!hasCells || Scroller.ViewportWidth <= 0 || Scroller.ViewportHeight <= 0)
        {
            return;
        }

        Cells.Width = table!.Columns.Count * CellWidth;
        Cells.Height = table.Samples.Count * CellHeight;
        headerOffset.X = -Scroller.HorizontalOffset;
        labelOffset.Y = -Scroller.VerticalOffset;
        var columns = Visible(Scroller.HorizontalOffset, Scroller.ViewportWidth, CellWidth, table.Columns.Count).ToHashSet();
        var samples = Visible(Scroller.VerticalOffset, Scroller.ViewportHeight, CellHeight, table.Samples.Count).Select(index => index + 1).ToHashSet();
        var positions = columns.SelectMany(column => samples.Select(sample => new SheetPosition(column, sample))).ToHashSet();
        var focus = Sheet!.Range?.Focus ?? new SheetPosition(0, 1);
        positions.Add(focus);
        cells.Update(positions, refreshes);
        headers.Update(columns, refreshes);
        labels.Update(samples, refreshes);
        foreach (var cell in cells.Views)
        {
            cell.TabIndex = cell.Position == focus ? 0 : 1;
        }

        static IEnumerable<int> Visible(double offset, double length, double size, int count)
        {
            var first = Math.Clamp((int)(offset / size), 0, count - 1);
            var last = Math.Clamp((int)((offset + length) / size), first, count - 1);
            return Enumerable.Range(first, last - first + 1);
        }
    }

    private void FocusCell(SheetPosition position)
    {
        if (cells.Find(position) is { } cell)
        {
            Cells.UpdateLayout();
            cell.Focus(FocusState.Programmatic);
            var left = position.Column * CellWidth;
            var top = (position.Sample - 1) * CellHeight;
            Scroller.ChangeView(
                Into(left, CellWidth, Scroller.HorizontalOffset, Scroller.ViewportWidth),
                Into(top, CellHeight, Scroller.VerticalOffset, Scroller.ViewportHeight),
                null,
                disableAnimation: true);
        }

        static double Into(double start, double size, double offset, double length) =>
            start < offset ? start : start + size > offset + length ? start + size - length : offset;
    }

    private void Select(SheetRange? range)
    {
        movesFocus = true;
        Sheet?.Select(range);
        movesFocus = false;
    }

    private void Press(SheetPosition position, bool extends)
    {
        if (Sheet is not { } sheet)
        {
            return;
        }

        if (extends)
        {
            Select(sheet.Range is { } current ? current with { Focus = position } : new SheetRange(position));
            return;
        }

        Select(new SheetRange(position));
        Open(sheet.EditCell(position), "Edit Value");
    }

    private void Open(RecordEdit? edit, string label)
    {
        if (edit is not null)
        {
            Chosen?.Invoke(new EditOption(label, edit));
        }
    }

    private async void OnKey(object sender, KeyRoutedEventArgs e)
    {
        if (Sheet is not { HasCells: true } sheet || e.OriginalSource is not SheetCellButton || IsHeld(VirtualKey.Menu))
        {
            return;
        }

        var isShifted = IsHeld(VirtualKey.Shift);
        e.Handled = true;
        if (IsHeld(VirtualKey.Control))
        {
            switch (e.Key)
            {
                case VirtualKey.C:
                    SheetClipboard.Copy(sheet);
                    break;
                case VirtualKey.V:
                    Open(sheet.Paste(await SheetClipboard.ReadAsync()), "Paste");
                    break;
                case VirtualKey.D:
                    await sheet.FillDownAsync();
                    break;
                case VirtualKey.F:
                    Open(sheet.Replace(inWholeTable: false), "Find & Replace");
                    break;
                case VirtualKey.A:
                    sheet.SelectAll();
                    break;
                case VirtualKey.Z when isShifted && sheet.CanRedo:
                case VirtualKey.Y when sheet.CanRedo:
                    await sheet.RedoAsync();
                    break;
                case VirtualKey.Z when !isShifted && sheet.CanUndo:
                    await sheet.UndoAsync();
                    break;
                default:
                    e.Handled = false;
                    break;
            }

            return;
        }

        SheetDirection? direction = e.Key switch
        {
            VirtualKey.Up => SheetDirection.Up,
            VirtualKey.Down => SheetDirection.Down,
            VirtualKey.Left => SheetDirection.Left,
            VirtualKey.Right => SheetDirection.Right,
            VirtualKey.Tab => isShifted ? SheetDirection.Previous : SheetDirection.Next,
            _ => null,
        };
        if (direction is { } way)
        {
            var moved = SheetRange.Move(sheet.Range, way, isShifted, sheet.Table!);
            if (e.Key == VirtualKey.Tab && moved?.Focus == sheet.Range?.Focus)
            {
                e.Handled = false;
                return;
            }

            Select(moved);
            return;
        }

        switch (e.Key)
        {
            case VirtualKey.Enter when sheet.Range is { } range:
                Open(sheet.EditCell(range.Focus), "Edit Value");
                break;
            case VirtualKey.Delete or VirtualKey.Back:
                await sheet.ClearAsync();
                break;
            case VirtualKey.Escape when sheet.Range is not null && (sheet.IsSelecting || sheet.Range.CellCount > 1):
                sheet.IsSelecting = false;
                Select(new SheetRange(sheet.Range.Focus));
                break;
            default:
                e.Handled = false;
                break;
        }
    }

    private void OnMenu(UIElement sender, ContextRequestedEventArgs e)
    {
        if (Sheet is not { HasCells: true } sheet || CellOf(e.OriginalSource) is not { } cell)
        {
            return;
        }

        e.Handled = true;
        var position = cell.Position;
        var column = sheet.Table!.Columns[position.Column];
        var canEdit = sheet.CanEdit && column.CanEdit;
        var menu = new MenuFlyout();
        if (canEdit)
        {
            Add("Edit Value", () => Press(position, extends: false));
        }

        Add("Extend Selection Here", () => Press(position, extends: true));
        Add("Select Column Samples", () => Select(new SheetRange(position with { Sample = 1 }, position with { Sample = sheet.Table.Samples.Count })));
        if (canEdit)
        {
            menu.Items.Add(new MenuFlyoutSeparator());
            Add("Fill Down", async () => await Including(position).FillDownAsync());
            Add("Fill Series", () => Open(Including(position).FillSeries(), "Fill Series"));
            Add("Clear Selection", async () => await Including(position).ClearAsync());
        }

        menu.Items.Add(new MenuFlyoutSeparator());
        Add("Copy", () => SheetClipboard.Copy(Including(position)));
        if (canEdit)
        {
            Add("Paste", async () =>
            {
                Select(new SheetRange(position));
                Open(sheet.Paste(await SheetClipboard.ReadAsync()), "Paste");
            });
        }

        if (e.TryGetPosition(cell, out var point))
        {
            menu.ShowAt(cell, point);
        }
        else
        {
            menu.ShowAt(cell, new Point(CellWidth / 2, CellHeight / 2));
        }

        void Add(string label, Action run)
        {
            var item = new MenuFlyoutItem { Text = label };
            item.Click += (_, _) => run();
            menu.Items.Add(item);
        }
    }

    private SheetViewModel Including(SheetPosition position)
    {
        if (Sheet!.Range?.Contains(position) != true)
        {
            Select(new SheetRange(position));
        }

        return Sheet;
    }

    private static SheetCellButton? CellOf(object source)
    {
        var element = source as DependencyObject;
        while (element is not null and not SheetCellButton)
        {
            element = VisualTreeHelper.GetParent(element);
        }

        return element as SheetCellButton;
    }

    private void OnScrolled(object sender, ScrollViewerViewChangedEventArgs e) => Update(refreshes: false);

    private void OnScrollerResized(object sender, SizeChangedEventArgs e) => Update(refreshes: false);

    private void OnFrozenResized(object sender, SizeChangedEventArgs e) =>
        ((Canvas)sender).Clip = new RectangleGeometry { Rect = new Rect(new Point(0, 0), e.NewSize) };
}

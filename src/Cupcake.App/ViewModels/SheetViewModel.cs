using CommunityToolkit.Mvvm.ComponentModel;
using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Cupcake.Core.Metadata.Sheets;

namespace Cupcake.App.ViewModels;

public sealed partial class SheetViewModel(BrowseSource source, Func<Task> saved) : ObservableObject
{
    private readonly SheetEditor editor = new(source);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCells))]
    [NotifyPropertyChangedFor(nameof(CanEdit))]
    [NotifyPropertyChangedFor(nameof(CanEditRange))]
    public partial SheetTable? Table { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEditRange))]
    [NotifyPropertyChangedFor(nameof(Status))]
    public partial SheetRange? Range { get; private set; }

    [ObservableProperty]
    public partial bool IsSelecting { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEdit))]
    [NotifyPropertyChangedFor(nameof(CanEditRange))]
    [NotifyPropertyChangedFor(nameof(CanUndo))]
    [NotifyPropertyChangedFor(nameof(CanRedo))]
    public partial bool IsApplying { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Status))]
    public partial string Message { get; private set; } = "";

    [ObservableProperty]
    public partial string Problem { get; set; } = "";

    public bool HasCells => Table is { IsEmpty: false };

    public bool CanEdit => HasCells && Table!.CanEdit && !IsApplying;

    public bool CanEditRange => CanEdit && Range is not null;

    public bool CanUndo => editor.UndoLabel is not null && !IsApplying;

    public bool CanRedo => editor.RedoLabel is not null && !IsApplying;

    public string UndoLabel => editor.UndoLabel is { } label ? $"Undo {label}" : "Undo";

    public string RedoLabel => editor.RedoLabel is { } label ? $"Redo {label}" : "Redo";

    public string Status => Message.Length > 0 ? Message
        : Range is { } range && HasCells ? Table!.Describe(range)
        : "";

    public void Show(SheetTable? table)
    {
        if (Equals(table, Table))
        {
            return;
        }

        var range = Table is { IsEmpty: false } before && table is not null ? Range?.Follow(before, table) : null;
        Range = null;
        Table = table;
        Range = range;
    }

    public void Select(SheetRange? range)
    {
        Message = "";
        Range = range;
    }

    public void SelectAll()
    {
        if (HasCells)
        {
            Select(Table!.Everything);
        }
    }

    public string Copy()
    {
        var area = Range ?? Table!.Everything;
        Message = area.CellCount == 1 ? "Copied 1 cell" : $"Copied {area.CellCount} cells";
        return TabbedText.Write(Table!, area);
    }

    public Task FillDownAsync() => CanEditRange ? ApplyAsync(SheetEdit.FillDown(Table!, Range!)) : Task.CompletedTask;

    public Task ClearAsync() => CanEditRange ? ApplyAsync(SheetEdit.Clear(Table!, Range!)) : Task.CompletedTask;

    public Task ApplyAsync(SheetEdit edit) => RunAsync(() => editor.ApplyAsync(edit));

    public Task UndoAsync() => RunAsync(() => editor.UndoAsync());

    public Task RedoAsync() => RunAsync(() => editor.RedoAsync());

    public RecordEdit? FillSeries() => CanEditRange ? new RecordEdit.FillCells(Table!, Range!) : null;

    public RecordEdit? Paste(string text) =>
        CanEdit ? new RecordEdit.PasteCells(Table!, Range?.Within(Table!).Start ?? new SheetPosition(0, 1), text) : null;

    public RecordEdit? Replace(bool inWholeTable) => CanEdit
        ? new RecordEdit.ReplaceInCells(Table!, Table!.Columns[Range?.Within(Table).Focus.Column ?? 0].Id, inWholeTable)
        : null;

    public RecordEdit? EditCell(SheetPosition position) => CanEdit && Table!.Columns[position.Column] is { CanEdit: true } column
        ? new RecordEdit.EditSampleValues(column.Id, position.Sample)
        : null;

    public void Record(SheetEdit edit)
    {
        editor.Record(edit);
        ShowHistory();
    }

    private async Task RunAsync(Func<Task<SheetOutcome>> work)
    {
        if (IsApplying)
        {
            return;
        }

        IsApplying = true;
        Problem = "";
        try
        {
            var outcome = await work();
            Message = outcome.Status;
            Problem = outcome.Problem;
            await saved();
        }
        finally
        {
            IsApplying = false;
            ShowHistory();
        }
    }

    private void ShowHistory()
    {
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
        OnPropertyChanged(nameof(UndoLabel));
        OnPropertyChanged(nameof(RedoLabel));
    }
}

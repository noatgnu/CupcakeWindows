using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;

namespace Cupcake.Core.Metadata.Sheets;

public enum CellState
{
    Filled,
    Empty,
    Required,
    Invalid,
    NotApplicable,
    Locked,
    Waiting,
    NotSaved,
}

public sealed record SheetCell(string Value, CellState State, string? Problem = null)
{
    public bool NeedsAttention => Problem is not null || State is CellState.Required or CellState.NotSaved;

    public string StateLabel => State switch
    {
        CellState.NotApplicable => "N/A",
        CellState.Waiting => "Waiting to sync",
        CellState.NotSaved => "Not saved on server",
        _ => State.ToString(),
    };
}

public sealed record SheetColumn(long Id, string Title, string Type, bool CanEdit, RowList<SheetCell> Cells)
{
    public bool IsMandatory { get; init; }

    public bool IsStaffOnly { get; init; }

    public bool IsReadOnly { get; init; }

    public bool IsHidden { get; init; }

    public RowList<EditOption> Edits { get; init; } = [];

    public ColumnRules? Rules { get; init; }

    public string ValueAt(int sample) => Cells[sample - 1].Value;

    public bool Equals(SheetColumn? other) => other is not null
        && (Id, Title, Type, CanEdit, IsMandatory, IsStaffOnly, IsReadOnly, IsHidden)
            == (other.Id, other.Title, other.Type, other.CanEdit, other.IsMandatory, other.IsStaffOnly, other.IsReadOnly, other.IsHidden)
        && Edits.Equals(other.Edits)
        && Cells.Equals(other.Cells);

    public override int GetHashCode() => HashCode.Combine(Id, Title, Cells.Count);
}

public sealed record SheetTable(long Id, RowList<SheetColumn> Columns, RowList<string> Samples, bool CanEdit)
{
    public string EmptyMessage { get; init; } = "";

    public bool IsEmpty => Columns.Count == 0 || Samples.Count == 0;

    public SheetRange Everything => new(new SheetPosition(0, 1), new SheetPosition(Columns.Count - 1, Samples.Count));

    public string Describe(SheetRange range)
    {
        var fitted = range.Within(this);
        var first = Columns[fitted.FirstColumn].Title;
        var columns = fitted.FirstColumn == fitted.LastColumn ? first : $"{first} to {Columns[fitted.LastColumn].Title}";
        return $"{columns} · {ColumnValues.Describe([.. fitted.Samples])}";
    }
}

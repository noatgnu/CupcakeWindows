using Cupcake.Core.Browsing;

namespace Cupcake.Core.Metadata.Sheets;

public sealed record PastedCell(long ColumnId, string ColumnTitle, SampleChange Change, bool IsLocked, string? Problem);

public sealed record PastedCells(RowList<PastedCell> Cells, int IgnoredRows, int IgnoredColumns)
{
    public int LockedCount => Cells.Count(cell => cell.IsLocked);

    public int EditableCount => Cells.Count - LockedCount;

    public int FlaggedCount => Cells.Count(cell => cell.Problem is not null);

    public int ValidCount => EditableCount - FlaggedCount;

    public static PastedCells Read(string text, SheetTable table, SheetPosition start, Func<ColumnRules, string, string?>? check = null)
    {
        var rows = TabbedText.Read(text);
        return new PastedCells(
            [
                .. from row in rows.Index()
                   let sample = start.Sample + row.Index
                   where sample <= table.Samples.Count
                   from value in row.Item.Index()
                   let index = start.Column + value.Index
                   where index < table.Columns.Count
                   let column = table.Columns[index]
                   select new PastedCell(
                       column.Id, column.Title, new SampleChange(sample, column.ValueAt(sample), value.Item), !column.CanEdit,
                       column.CanEdit && column.Rules is { } rules ? check is null ? rules.ProblemWith(value.Item) : check(rules, value.Item) : null),
            ],
            Math.Max(0, start.Sample + rows.Count - 1 - table.Samples.Count),
            Math.Max(0, start.Column + rows.Select(row => row.Count).DefaultIfEmpty().Max() - table.Columns.Count));
    }

    public SheetEdit ToEdit(bool includesFlagged) => SheetEdit.From(
        "Paste",
        Cells.Where(cell => !cell.IsLocked && (includesFlagged || cell.Problem is null)).Select(cell => (cell.ColumnId, cell.Change)));
}

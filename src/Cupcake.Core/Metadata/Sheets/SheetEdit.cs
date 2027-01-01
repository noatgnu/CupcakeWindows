using Cupcake.Core.Browsing;

namespace Cupcake.Core.Metadata.Sheets;

public sealed record SampleChange(int Sample, string Before, string After);

public sealed record ColumnChange(long ColumnId, RowList<SampleChange> Samples)
{
    public ColumnChange Reversed => this with { Samples = [.. Samples.Select(change => new SampleChange(change.Sample, change.After, change.Before))] };

    internal ColumnChange WithoutNewer(IReadOnlyList<string> values) => this with
    {
        Samples = [.. Samples.Where(change => change.Sample <= values.Count && values[change.Sample - 1].Trim() == change.Before.Trim())],
    };
}

public sealed record SheetEdit(string Label, RowList<ColumnChange> Columns)
{
    public int CellCount => Columns.Sum(column => column.Samples.Count);

    public bool IsEmpty => Columns.Count == 0;

    public SheetEdit Reversed => this with { Columns = [.. Columns.Select(column => column.Reversed)] };

    public static SheetEdit FillDown(SheetTable table, SheetRange range)
    {
        var area = range.Within(table);
        var source = area.FirstSample == area.LastSample ? area.FirstSample - 1 : area.FirstSample;
        return source < 1
            ? new SheetEdit("Fill Down", [])
            : Change("Fill Down", table, area.Columns, area.Samples.Where(sample => sample != source), (column, _) => column.ValueAt(source));
    }

    public static SheetEdit FillSeries(SheetTable table, SheetRange range, SampleSeries series)
    {
        var area = range.Within(table);
        var last = area.FirstSample == area.LastSample ? table.Samples.Count : area.LastSample;
        return Change(
            "Fill Series", table, area.Columns, Enumerable.Range(area.FirstSample, last - area.FirstSample + 1),
            (_, sample) => series.ValueAt(sample - area.FirstSample));
    }

    public static SheetEdit Clear(SheetTable table, SheetRange range)
    {
        var area = range.Within(table);
        return Change("Clear Range", table, area.Columns, area.Samples, (_, _) => "");
    }

    internal static SheetEdit From(string label, IEnumerable<(long ColumnId, SampleChange Change)> changes) => new(
        label,
        [
            .. changes
                .Where(entry => entry.Change.Before != entry.Change.After)
                .GroupBy(entry => entry.ColumnId, entry => entry.Change)
                .Select(column => new ColumnChange(column.Key, [.. column])),
        ]);

    private static SheetEdit Change(
        string label, SheetTable table, IEnumerable<int> columns, IEnumerable<int> samples, Func<SheetColumn, int, string> valueFor) => From(
        label,
        from column in columns.Select(index => table.Columns[index])
        where column.CanEdit
        from sample in samples
        select (column.Id, new SampleChange(sample, column.ValueAt(sample), valueFor(column, sample))));
}

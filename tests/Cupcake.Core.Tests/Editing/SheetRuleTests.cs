using Cupcake.Core.Browsing;
using Cupcake.Core.Metadata;
using Cupcake.Core.Metadata.Sheets;
using Cupcake.Core.Notebooks.Entities;
using Xunit;

namespace Cupcake.Core.Tests.Editing;

public sealed class SheetRuleTests
{
    private static readonly SheetColumn Organism = Column(1, "organism", "human", "", "", "");
    private static readonly SheetColumn Name = Column(2, "source name", "sample 01", "", "", "");
    private static readonly SheetColumn Instrument = Column(3, "instrument", "Orbitrap", "Orbitrap", "Orbitrap", "Orbitrap") with { CanEdit = false };
    private static readonly SheetTable Table = TableOf(Organism, Name, Instrument);

    [Fact]
    public void FillDownCopiesTheTopCellAndSkipsLockedColumns()
    {
        var edit = SheetEdit.FillDown(Table, Area(0, 1, 2, 4));
        Assert.Equal([1L, 2L], edit.Columns.Select(column => column.ColumnId));
        Assert.Equal([new SampleChange(2, "", "human"), new(3, "", "human"), new(4, "", "human")], edit.Columns[0].Samples);
        Assert.True(SheetEdit.FillDown(Table, Area(0, 1, 0, 1)).IsEmpty);
        Assert.Equal([new SampleChange(2, "", "human")], Assert.Single(SheetEdit.FillDown(Table, Area(0, 2, 0, 2)).Columns).Samples);
    }

    [Theory]
    [InlineData("sample 01", "sample 01, sample 02")]
    [InlineData("S9", "S9, S10")]
    [InlineData("liver", "liver 1, liver 2")]
    [InlineData("  ", "sample 1, sample 2")]
    [InlineData("0", "0, 1")]
    [InlineData("x99999999999999999999", "x1, x2")]
    public void ASeriesContinuesWhatTheFirstCellHolds(string seed, string expected)
    {
        var series = SampleSeries.From(seed);
        Assert.Equal(expected, $"{series.ValueAt(0)}, {series.ValueAt(1)}");
    }

    [Fact]
    public void ASeriesCanCountBackwardsAndNeedsNoPlaceholder()
    {
        var series = new SampleSeries("T", 1, -2, 3);
        Assert.Equal(["T001", "T-01", "T-03"], Enumerable.Range(0, 3).Select(series.ValueAt));
    }

    [Fact]
    public void FillSeriesRunsToTheEndFromASingleCell()
    {
        var series = SampleSeries.From("sample 01");
        Assert.Equal(["sample 02", "sample 03"], After(SheetEdit.FillSeries(Table, Area(1, 1, 1, 3), series)));
        Assert.Equal(["sample 01", "sample 02", "sample 03"], After(SheetEdit.FillSeries(Table, Area(1, 2, 1, 2), series)));
    }

    [Fact]
    public void ClearingOnlyTouchesCellsThatHoldSomething()
    {
        var edit = SheetEdit.Clear(Table, Area(2, 2, 0, 1));
        Assert.Equal([1L, 2L], edit.Columns.Select(column => column.ColumnId));
        Assert.Equal([new SampleChange(1, "human", "")], edit.Columns[0].Samples);
        Assert.Equal([new SampleChange(1, "", "human")], edit.Reversed.Columns[0].Samples);
    }

    [Fact]
    public void CopiedCellsReadBackTheSame()
    {
        var table = TableOf(Column(1, "a", "x\ty", "say \"hi\"", "two\nlines", ""), Column(2, "b", "1", "2", "3", "4"));
        var text = TabbedText.Write(table, table.Everything);
        Assert.Equal("\"x\ty\"\t1\n\"say \"\"hi\"\"\"\t2\n\"two\nlines\"\t3\n\t4", text);
        Assert.Equal([["x\ty", "1"], ["say \"hi\"", "2"], ["two\nlines", "3"], ["", "4"]], TabbedText.Read(text.ReplaceLineEndings("\r\n")));
        Assert.Equal([["a", ""], [""], ["b"]], TabbedText.Read("a\t\r\n\r\nb\r\n"));
        Assert.Empty(TabbedText.Read(""));
    }

    [Fact]
    public void PastedValuesAreCheckedAndLockedCellsSkipped()
    {
        var rules = new CachedMetadataColumn
        {
            ServerId = 2, MetadataTableServerId = 1, Name = "temperature", Type = "characteristics", InputType = "number_with_unit", Units = ["C", "K"],
        };
        var table = new SheetTable(
            1, [Column(1, "organism", "human", "human"), Column(2, "temperature", "37 C", "37 C") with { Rules = ColumnRules.Of(rules) },
                Column(3, "instrument", "Orbitrap", "Orbitrap") with { CanEdit = false }],
            ["Sample 1", "Sample 2"], true);
        var pasted = PastedCells.Read("mouse\t25 C\tskipped\nrat\t99 F\tskipped\textra\nmore\t10 C", table, new SheetPosition(0, 1));
        Assert.Equal((1, 1), (pasted.IgnoredRows, pasted.IgnoredColumns));
        Assert.Equal((4, 2, 1, 3), (pasted.EditableCount, pasted.LockedCount, pasted.FlaggedCount, pasted.ValidCount));
        Assert.Equal(["mouse", "rat", "25 C"], After(pasted.ToEdit(includesFlagged: false)));
        Assert.Equal(["mouse", "rat", "25 C", "99 F"], After(pasted.ToEdit(includesFlagged: true)));
        Assert.Equal(["mouse"], After(PastedCells.Read("mouse", table, new SheetPosition(0, 2)).ToEdit(includesFlagged: true)));
    }

    [Theory]
    [InlineData("control", false, false, 1L, 2, 0)]
    [InlineData("control", false, false, null, 4, 2)]
    [InlineData("CONTROL", false, false, null, 4, 2)]
    [InlineData("CONTROL", true, false, null, 0, 0)]
    [InlineData("control batch", false, true, null, 2, 0)]
    [InlineData("control", false, true, null, 0, 0)]
    [InlineData("", false, false, null, 0, 0)]
    public void TextIsFoundInAColumnOrTheWholeTable(string find, bool matchesCase, bool matchesCell, long? column, int found, int locked)
    {
        var table = TableOf(
            Column(1, "tissue", "liver control", "brain control"), Column(2, "note", "control batch", "control batch"),
            Column(3, "staff", "control secret", "control secret") with { CanEdit = false });
        var (matches, lockedCount) = new TextReplacement(find, "treated", matchesCase, matchesCell).In(table, column);
        Assert.Equal((found, locked), (matches.Count, lockedCount));
    }

    [Fact]
    public void HistoryKeepsTheLatestEditsAndForgetsRedoAfterANewOne()
    {
        var history = new EditHistory(2);
        foreach (var label in new[] { "one", "two", "three" })
        {
            history.Record(SheetEdit.Clear(Table, Area(0, 1, 0, 1)) with { Label = label });
        }

        history.Record(new SheetEdit("nothing", []));
        var nothing = new SheetEdit("nothing", []);
        history.Undone(history.NextUndo!, nothing);
        Assert.Equal(("two", "three"), (history.NextUndo!.Label, history.NextRedo!.Label));
        history.Redone(history.NextRedo!, nothing);
        history.Undone(history.NextUndo!, nothing);
        history.Undone(history.NextUndo!, nothing);
        Assert.Null(history.NextUndo);
        history.Record(SheetEdit.Clear(Table, Area(0, 1, 0, 1)));
        Assert.Null(history.NextRedo);
    }

    [Theory]
    [InlineData(SheetDirection.Down, false, 0, 2, 0, 2)]
    [InlineData(SheetDirection.Up, false, 0, 1, 0, 1)]
    [InlineData(SheetDirection.Right, true, 0, 1, 1, 1)]
    [InlineData(SheetDirection.Next, true, 1, 1, 1, 1)]
    [InlineData(SheetDirection.Previous, false, 0, 1, 0, 1)]
    public void ArrowsMoveOrStretchTheSelection(SheetDirection direction, bool extends, int column, int sample, int focusColumn, int focusSample)
    {
        var moved = SheetRange.Move(null, direction, extends, Table)!;
        Assert.Equal(new SheetPosition(focusColumn, focusSample), moved.Focus);
        Assert.Equal(extends && direction == SheetDirection.Right ? new SheetPosition(0, 1) : new SheetPosition(column, sample), moved.Anchor);
    }

    [Fact]
    public void TabWrapsToTheNextSample()
    {
        Assert.Equal(new SheetPosition(0, 2), SheetRange.Move(Area(2, 1, 2, 1), SheetDirection.Next, false, Table)!.Focus);
        Assert.Equal(new SheetPosition(2, 1), SheetRange.Move(Area(0, 2, 0, 2), SheetDirection.Previous, false, Table)!.Focus);
        Assert.Equal(new SheetPosition(2, 4), SheetRange.Move(Area(2, 4, 2, 4), SheetDirection.Next, false, Table)!.Focus);
        Assert.Null(SheetRange.Move(null, SheetDirection.Down, false, TableOf()));
    }

    [Fact]
    public void TheSelectionFollowsItsColumns()
    {
        var (a, b, c, d) = (Column(1, "a", "", ""), Column(2, "b", "", ""), Column(3, "c", "", ""), Column(4, "d", "", ""));
        var before = TableOf(a, b, c, d);
        var range = Area(1, 2, 2, 1);
        Assert.Equal(Area(0, 2, 1, 1), range.Follow(before, TableOf(b, c, d)));
        Assert.Null(range.Follow(before, TableOf(a, c, d)));
        Assert.Null(range.Follow(before, TableOf(a, b, d, c)));
        Assert.Equal(Area(1, 1, 2, 1), range.Follow(before, TableOf(a, Column(2, "b", ""), Column(3, "c", ""), d)));
    }

    private static SheetRange Area(int column, int sample, int lastColumn, int lastSample) =>
        new(new SheetPosition(column, sample), new SheetPosition(lastColumn, lastSample));

    private static IEnumerable<string> After(SheetEdit edit) => edit.Columns.SelectMany(column => column.Samples).Select(change => change.After);

    private static SheetColumn Column(long id, string title, params string[] values) =>
        new(id, title, "characteristics", true, [.. values.Select(value => new SheetCell(value, CellState.Filled))]);

    private static SheetTable TableOf(params SheetColumn[] columns) => new(
        1, [.. columns], [.. Enumerable.Range(1, columns.Length == 0 ? 0 : columns.Min(column => column.Cells.Count)).Select(index => $"Sample {index}")], true);
}

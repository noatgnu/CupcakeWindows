namespace Cupcake.Core.Metadata.Sheets;

public enum SheetDirection
{
    Up,
    Down,
    Left,
    Right,
    Next,
    Previous,
}

public readonly record struct SheetPosition(int Column, int Sample);

public sealed record SheetRange(SheetPosition Anchor, SheetPosition Focus)
{
    public SheetRange(SheetPosition only)
        : this(only, only)
    {
    }

    public int FirstColumn => Math.Min(Anchor.Column, Focus.Column);

    public int LastColumn => Math.Max(Anchor.Column, Focus.Column);

    public int FirstSample => Math.Min(Anchor.Sample, Focus.Sample);

    public int LastSample => Math.Max(Anchor.Sample, Focus.Sample);

    public SheetPosition Start => new(FirstColumn, FirstSample);

    public int CellCount => (LastColumn - FirstColumn + 1) * (LastSample - FirstSample + 1);

    public IEnumerable<int> Columns => Enumerable.Range(FirstColumn, LastColumn - FirstColumn + 1);

    public IEnumerable<int> Samples => Enumerable.Range(FirstSample, LastSample - FirstSample + 1);

    public bool Contains(SheetPosition position) =>
        position.Column >= FirstColumn && position.Column <= LastColumn && position.Sample >= FirstSample && position.Sample <= LastSample;

    public SheetRange Within(SheetTable table) => new(Fit(Anchor, table), Fit(Focus, table));

    public static SheetRange? Move(SheetRange? current, SheetDirection direction, bool extends, SheetTable table)
    {
        if (table.IsEmpty)
        {
            return null;
        }

        var start = (current ?? new SheetRange(new SheetPosition(0, 1))).Within(table);
        var here = start.Focus;
        var next = direction switch
        {
            SheetDirection.Up => here with { Sample = here.Sample - 1 },
            SheetDirection.Down => here with { Sample = here.Sample + 1 },
            SheetDirection.Left => here with { Column = here.Column - 1 },
            SheetDirection.Right => here with { Column = here.Column + 1 },
            SheetDirection.Next when here.Column + 1 < table.Columns.Count => here with { Column = here.Column + 1 },
            SheetDirection.Next when here.Sample < table.Samples.Count => new SheetPosition(0, here.Sample + 1),
            SheetDirection.Previous when here.Column > 0 => here with { Column = here.Column - 1 },
            SheetDirection.Previous when here.Sample > 1 => new SheetPosition(table.Columns.Count - 1, here.Sample - 1),
            _ => here,
        };
        next = Fit(next, table);
        return extends && direction is not (SheetDirection.Next or SheetDirection.Previous) ? start with { Focus = next } : new SheetRange(next);
    }

    public SheetRange? Follow(SheetTable before, SheetTable after)
    {
        if (after.IsEmpty)
        {
            return null;
        }

        var old = Within(before);
        if (Moved(old.Anchor) is not { } anchor || Moved(old.Focus) is not { } focus)
        {
            return null;
        }

        var moved = new SheetRange(anchor, focus);
        return moved.LastColumn - moved.FirstColumn == old.LastColumn - old.FirstColumn ? moved.Within(after) : null;

        SheetPosition? Moved(SheetPosition position)
        {
            var id = before.Columns[position.Column].Id;
            for (var index = 0; index < after.Columns.Count; index++)
            {
                if (after.Columns[index].Id == id)
                {
                    return position with { Column = index };
                }
            }

            return null;
        }
    }

    private static SheetPosition Fit(SheetPosition position, SheetTable table) => new(
        Math.Clamp(position.Column, 0, table.Columns.Count - 1), Math.Clamp(position.Sample, 1, table.Samples.Count));
}

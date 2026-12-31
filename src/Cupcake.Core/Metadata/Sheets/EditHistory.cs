namespace Cupcake.Core.Metadata.Sheets;

public sealed class EditHistory(int limit = 50)
{
    private readonly List<SheetEdit> done = [];
    private readonly List<SheetEdit> undone = [];

    public SheetEdit? NextUndo => done.LastOrDefault();

    public SheetEdit? NextRedo => undone.LastOrDefault();

    public void Record(SheetEdit edit)
    {
        if (edit.IsEmpty)
        {
            return;
        }

        done.Add(edit);
        if (done.Count > limit)
        {
            done.RemoveAt(0);
        }

        undone.Clear();
    }

    public void Undone(SheetEdit moved, SheetEdit remaining) => Move(done, undone, moved, remaining);

    public void Redone(SheetEdit moved, SheetEdit remaining) => Move(undone, done, moved, remaining);

    private static void Move(List<SheetEdit> from, List<SheetEdit> to, SheetEdit moved, SheetEdit remaining)
    {
        from.RemoveAt(from.Count - 1);
        if (!remaining.IsEmpty)
        {
            from.Add(remaining);
        }

        if (!moved.IsEmpty)
        {
            to.Add(moved);
        }
    }
}

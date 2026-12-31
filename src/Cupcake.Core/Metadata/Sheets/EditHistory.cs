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

    public void Undone() => Move(done, undone);

    public void Redone() => Move(undone, done);

    private static void Move(List<SheetEdit> from, List<SheetEdit> to)
    {
        to.Add(from[^1]);
        from.RemoveAt(from.Count - 1);
    }
}

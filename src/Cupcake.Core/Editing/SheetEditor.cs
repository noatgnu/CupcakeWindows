using Cupcake.Core.Browsing;
using Cupcake.Core.Metadata.Sheets;

namespace Cupcake.Core.Editing;

public sealed record SheetOutcome(string Status, string Problem = "", bool HasChanges = false);

public sealed class SheetEditor
{
    private readonly ISheetTarget target;
    private readonly EditHistory history = new();

    public SheetEditor(BrowseSource source)
        : this(new NotebookSheetTarget(source))
    {
    }

    public SheetEditor(ISheetTarget target)
    {
        this.target = target;
    }

    public string? UndoLabel => history.NextUndo?.Label;

    public string? RedoLabel => history.NextRedo?.Label;

    public void Record(SheetEdit edit) => history.Record(edit);

    public async Task<SheetOutcome> ApplyAsync(SheetEdit edit, CancellationToken cancellationToken = default)
    {
        var (outcome, saved, _) = await SendAsync(edit, edit.Label, false, cancellationToken).ConfigureAwait(false);
        history.Record(saved);
        return outcome;
    }

    public async Task<SheetOutcome> UndoAsync(CancellationToken cancellationToken = default)
    {
        if (history.NextUndo is not { } edit)
        {
            return new SheetOutcome("");
        }

        var (outcome, saved, failed) = await SendAsync(edit.Reversed, $"Undo {edit.Label}", true, cancellationToken).ConfigureAwait(false);
        history.Undone(saved.Reversed, failed.Reversed);
        return outcome;
    }

    public async Task<SheetOutcome> RedoAsync(CancellationToken cancellationToken = default)
    {
        if (history.NextRedo is not { } edit)
        {
            return new SheetOutcome("");
        }

        var (outcome, saved, failed) = await SendAsync(edit, $"Redo {edit.Label}", true, cancellationToken).ConfigureAwait(false);
        history.Redone(saved, failed);
        return outcome;
    }

    private async Task<(SheetOutcome Outcome, SheetEdit Saved, SheetEdit Failed)> SendAsync(
        SheetEdit edit, string label, bool keepsNewerValues, CancellationToken cancellationToken)
    {
        var (saved, failed, kept, failures, isQueued) = await target.SaveAsync(edit, keepsNewerValues, cancellationToken).ConfigureAwait(false);
        var problems = failures.ToList();
        if (kept > 0)
        {
            problems.Add(kept == 1
                ? "1 cell was left alone because it has changed since."
                : $"{kept} cells were left alone because they have changed since.");
        }

        var done = edit with { Columns = [.. saved] };
        var cells = done.CellCount == 1 ? "1 cell" : $"{done.CellCount} cells";
        return (
            new SheetOutcome(
                edit.IsEmpty ? "No cells changed" : done.IsEmpty ? "" : $"{label}: {cells} {(isQueued ? "waiting to sync" : "updated")}",
                string.Join('\n', problems.Distinct()),
                !done.IsEmpty),
            done,
            edit with { Columns = [.. failed] });
    }
}

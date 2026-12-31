using System.Net;
using Cupcake.Core.Browsing;
using Cupcake.Core.Browsing.Records;
using Cupcake.Core.Metadata;
using Cupcake.Core.Metadata.Sheets;
using Cupcake.Core.Networking;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Sync;

namespace Cupcake.Core.Editing;

public sealed record SheetOutcome(string Status, string Problem = "", bool HasChanges = false);

public sealed class SheetEditor(BrowseSource source)
{
    private readonly EditHistory history = new();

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
        var saved = new List<ColumnChange>();
        var failed = new List<ColumnChange>();
        var kept = 0;
        var problems = new List<string>();
        var isQueued = false;
        foreach (var change in edit.Columns)
        {
            try
            {
                var current = keepsNewerValues ? await WithoutNewerValuesAsync(change, cancellationToken).ConfigureAwait(false) : change;
                kept += change.Samples.Count - current.Samples.Count;
                if (current.Samples.Count > 0)
                {
                    isQueued |= await SendAsync(current, cancellationToken).ConfigureAwait(false);
                    saved.Add(current);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                failed.Add(change);
                problems.Add(Problems.Describe(exception));
            }
        }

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

    private async Task<ColumnChange> WithoutNewerValuesAsync(ColumnChange change, CancellationToken cancellationToken)
    {
        var values = await source.ReadAsync(
            async (context, viewer) =>
            {
                var (column, table) = await MetadataTablePage.RequireEditableAsync(context, viewer, change.ColumnId, cancellationToken)
                    .ConfigureAwait(false);
                return ColumnValues.BySample(column, table.SampleCount);
            },
            cancellationToken).ConfigureAwait(false);
        return change with
        {
            Samples = [.. change.Samples.Where(sample => sample.Sample <= values.Count && values[sample.Sample - 1].Trim() == sample.Before.Trim())],
        };
    }

    private async Task<bool> SendAsync(ColumnChange change, CancellationToken cancellationToken)
    {
        var (column, isWaiting) = await source.ReadAsync(
            async (context, viewer) => (
                (await MetadataTablePage.RequireEditableAsync(context, viewer, change.ColumnId, cancellationToken).ConfigureAwait(false)).Column,
                await context.HasWaitingValuesAsync(change.ColumnId, cancellationToken).ConfigureAwait(false)),
            cancellationToken).ConfigureAwait(false);
        if (source.IsConnected && column.ServerId > 0 && !isWaiting)
        {
            try
            {
                await source.OnServerAsync(
                    (_, services, running) => services.Columns.SendSampleValuesAsync(Guid.Empty, PayloadFor(change, column.MetadataTableServerId, column.UpdatedAt), running),
                    cancellationToken).ConfigureAwait(false);
                return false;
            }
            catch (ApiTransportException)
            {
            }
            catch (ApiHttpException exception) when (exception.StatusCode == HttpStatusCode.Conflict)
            {
                await source.OnServerAsync(
                    (_, services, running) => services.Columns.RefreshTableAsync(column.MetadataTableServerId, null, running), cancellationToken)
                    .ConfigureAwait(false);
                throw new SyncException($"The column {column.Title} changed on the server. The latest values are now shown.");
            }
        }

        await source.WriteAsync(context => SaveAsync(context, change, cancellationToken), cancellationToken).ConfigureAwait(false);
        return source.Sync is not null;
    }

    private async Task SaveAsync(NotebookContext context, ColumnChange change, CancellationToken cancellationToken)
    {
        var column = await MetadataForms.RequireColumnAsync(context, change.ColumnId, cancellationToken).ConfigureAwait(false);
        ColumnValues.SetSamples(column, change.Samples.ToDictionary(sample => sample.Sample, sample => sample.After));
        if (source.Sync is not null)
        {
            await context.EnqueueSampleValuesAsync(PayloadFor(change, column.MetadataTableServerId, column.UpdatedAt), cancellationToken)
                .ConfigureAwait(false);
        }
    }

    private static BulkUpdateMetadataColumnValuesPayload PayloadFor(ColumnChange change, long tableId, string? updatedAt) => new(
        change.ColumnId, tableId, [.. change.Samples.Select(sample => new SampleValue(sample.Sample, sample.After))], updatedAt);
}

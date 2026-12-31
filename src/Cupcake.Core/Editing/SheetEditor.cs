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
        var (outcome, saved) = await SendAsync(edit, edit.Label, cancellationToken).ConfigureAwait(false);
        history.Record(saved);
        return outcome;
    }

    public async Task<SheetOutcome> UndoAsync(CancellationToken cancellationToken = default)
    {
        if (history.NextUndo is not { } edit)
        {
            return new SheetOutcome("");
        }

        var (outcome, saved) = await SendAsync(edit.Reversed, $"Undo {edit.Label}", cancellationToken).ConfigureAwait(false);
        if (!saved.IsEmpty)
        {
            history.Undone();
        }

        return outcome;
    }

    public async Task<SheetOutcome> RedoAsync(CancellationToken cancellationToken = default)
    {
        if (history.NextRedo is not { } edit)
        {
            return new SheetOutcome("");
        }

        var (outcome, saved) = await SendAsync(edit, $"Redo {edit.Label}", cancellationToken).ConfigureAwait(false);
        if (!saved.IsEmpty)
        {
            history.Redone();
        }

        return outcome;
    }

    private async Task<(SheetOutcome Outcome, SheetEdit Saved)> SendAsync(SheetEdit edit, string label, CancellationToken cancellationToken)
    {
        var saved = new List<ColumnChange>();
        var problems = new List<string>();
        var isQueued = false;
        foreach (var change in edit.Columns)
        {
            try
            {
                isQueued |= await SendAsync(change, cancellationToken).ConfigureAwait(false);
                saved.Add(change);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                problems.Add(Problems.Describe(exception));
            }
        }

        var done = edit with { Columns = [.. saved] };
        var cells = done.CellCount == 1 ? "1 cell" : $"{done.CellCount} cells";
        return (
            new SheetOutcome(
                edit.IsEmpty ? "No cells changed" : done.IsEmpty ? "" : $"{label}: {cells} {(isQueued ? "waiting to sync" : "updated")}",
                string.Join('\n', problems.Distinct()),
                !done.IsEmpty),
            done);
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

using System.Net;
using Cupcake.Core.Browsing;
using Cupcake.Core.Browsing.Records;
using Cupcake.Core.Metadata;
using Cupcake.Core.Metadata.Sheets;
using Cupcake.Core.Networking;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Sync;

namespace Cupcake.Core.Editing;

internal sealed class NotebookSheetTarget(BrowseSource source) : ISheetTarget
{
    public async Task<SheetSaved> SaveAsync(SheetEdit edit, bool keepsNewerValues, CancellationToken cancellationToken)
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

        return new SheetSaved(saved, failed, kept, problems, isQueued);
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
        return change.WithoutNewer(values);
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

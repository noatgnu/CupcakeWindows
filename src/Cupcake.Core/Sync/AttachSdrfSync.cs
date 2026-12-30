using System.Globalization;
using System.Text;
using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks.Entities;

namespace Cupcake.Core.Sync;

internal sealed class AttachSdrfSync(SyncConnection connection, InstrumentJobSync jobs, AttachSdrfHandler handler)
{
    private const int MaximumReuploads = 3;

    public async Task SendAsync(OutboxEntry entry, CancellationToken cancellationToken)
    {
        var payload = OutboxPayload.Read<AttachLocalSdrfToJobPayload>(entry);
        var (jobServerId, cachedTableId) = await FindJobAsync(payload, cancellationToken).ConfigureAwait(false);
        var jobName = payload.JobName;
        if (payload.MetadataTableServerId is not { } tableId)
        {
            var existingTableId = cachedTableId;
            if (existingTableId is null)
            {
                var job = await jobs.RefreshAsync(jobServerId, cancellationToken).ConfigureAwait(false);
                jobName = string.IsNullOrEmpty(job.JobName) ? jobName : job.JobName;
                existingTableId = job.MetadataTable;
            }

            tableId = existingTableId is { } found
                ? await UseTableAsync(entry.Id, jobServerId, found, cancellationToken).ConfigureAwait(false)
                : await CreateTableAsync(entry.Id, jobServerId, jobName, payload.SampleCount, cancellationToken).ConfigureAwait(false);
        }

        payload = payload with { JobServerId = jobServerId, MetadataTableServerId = tableId };
        for (var reuploads = 0; ; reuploads++)
        {
            var table = await UploadAsync(entry.Id, tableId, payload, cancellationToken).ConfigureAwait(false);
            var next = await handler(new AttachSdrfEvent.Succeeded(
                payload.DocumentId,
                payload.JobClientId,
                jobServerId,
                jobName,
                tableId,
                payload.TsvSnapshot,
                payload.SnapshotVersion,
                table.Columns)).ConfigureAwait(false);
            if (next is null || next.SnapshotVersion <= payload.SnapshotVersion || reuploads >= MaximumReuploads)
            {
                return;
            }

            payload = payload with
            {
                TsvSnapshot = next.TsvSnapshot,
                SnapshotVersion = next.SnapshotVersion,
                SampleCount = next.SampleCount,
            };
            await SavePayloadAsync(entry.Id, _ => payload, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<(long ServerId, long? TableId)> FindJobAsync(AttachLocalSdrfToJobPayload payload, CancellationToken cancellationToken)
    {
        using var context = connection.Notebook.CreateContext();
        var job = await context.InstrumentJobs.FindAsync([payload.JobClientId], cancellationToken).ConfigureAwait(false)
            ?? throw new AttachSdrfException("The target job was deleted.");
        return (job.ServerId ?? payload.JobServerId ?? throw new ParentNotSyncedException(), job.MetadataTableServerId);
    }

    private async Task<long> UseTableAsync(Guid entryId, long jobServerId, long tableId, CancellationToken cancellationToken)
    {
        var table = await FetchTableAsync(tableId, cancellationToken).ConfigureAwait(false);
        await SaveTargetAsync(entryId, jobServerId, tableId, cancellationToken).ConfigureAwait(false);
        return table.Columns.Count == 0
            ? tableId
            : throw new AttachSdrfException(
                "This job already has a metadata table on the server. Retry replaces it with this file; Discard keeps the server table.");
    }

    private async Task<long> CreateTableAsync(
        Guid entryId, long jobServerId, string jobName, int sampleCount, CancellationToken cancellationToken)
    {
        var table = await connection.PostAsync<CreateMetadataTableRequest, MetadataTableDto>(
            "metadata-tables/",
            new CreateMetadataTableRequest { Name = $"{jobName} - Metadata", SampleCount = Math.Max(1, sampleCount) },
            cancellationToken).ConfigureAwait(false);
        await jobs.AttachTableAsync(jobServerId, table.Id, cancellationToken).ConfigureAwait(false);
        await SaveTargetAsync(entryId, jobServerId, table.Id, cancellationToken).ConfigureAwait(false);
        return table.Id;
    }

    private async Task<MetadataTableDto> UploadAsync(
        Guid entryId, long tableId, AttachLocalSdrfToJobPayload payload, CancellationToken cancellationToken)
    {
        var form = new MultipartForm()
            .AddField("metadata_table_id", tableId.ToString(CultureInfo.InvariantCulture))
            .AddField("replace_existing", "true")
            .AddField("create_pools", "true")
            .AddField("import_type", "user_metadata")
            .AddField("override_sample_count", "true")
            .AddField("async_processing", "false")
            .AddFile("file", payload.FileName, "text/tab-separated-values", Encoding.UTF8.GetBytes(payload.TsvSnapshot));
        using (IdempotencyKey.Use($"{entryId}:v{payload.SnapshotVersion}"))
        {
            await connection.Client.SendMultipartAsync<SdrfImportResponse>(
                "metadata-management/import_sdrf_file/", form, cancellationToken: cancellationToken).ConfigureAwait(false);
        }

        var table = await FetchTableAsync(tableId, cancellationToken).ConfigureAwait(false);
        await connection.SaveAsync(
            async context =>
            {
                await MetadataRows.StoreTableAsync(context, table, payload.JobClientId, cancellationToken).ConfigureAwait(false);
                await MetadataRows.StoreColumnsAsync(context, table.Id, table.Columns, cancellationToken).ConfigureAwait(false);
                if (await context.InstrumentJobs.FindAsync([payload.JobClientId], cancellationToken).ConfigureAwait(false) is { } job)
                {
                    job.MetadataTableServerId = table.Id;
                }
            },
            cancellationToken).ConfigureAwait(false);
        return table;
    }

    private Task<MetadataTableDto> FetchTableAsync(long tableId, CancellationToken cancellationToken) =>
        connection.GetAsync<MetadataTableDto>($"metadata-tables/{tableId}/", cancellationToken);

    private Task SaveTargetAsync(Guid entryId, long jobServerId, long tableId, CancellationToken cancellationToken) =>
        SavePayloadAsync(
            entryId, payload => payload with { JobServerId = jobServerId, MetadataTableServerId = tableId }, cancellationToken);

    private Task SavePayloadAsync(
        Guid entryId, Func<AttachLocalSdrfToJobPayload, AttachLocalSdrfToJobPayload> change, CancellationToken cancellationToken) =>
        connection.SaveAsync(
            async context =>
            {
                if (await context.OutboxEntries.FindAsync([entryId], cancellationToken).ConfigureAwait(false) is { } entry)
                {
                    entry.PayloadJson = OutboxPayload.Write(change(OutboxPayload.Read<AttachLocalSdrfToJobPayload>(entry)));
                }
            },
            cancellationToken);
}

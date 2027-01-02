using System.Collections.Concurrent;
using System.Globalization;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Networking;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;
using System.Net;

namespace Cupcake.Core.Sync;

internal sealed class MetadataColumnSync(SyncConnection connection)
{
    private readonly ConcurrentDictionary<long, string> tableNames = [];

    public async Task SendValueAsync(Guid entryId, UpdateMetadataColumnValuePayload payload, CancellationToken cancellationToken)
    {
        RequireServerColumn(payload.ColumnServerId);
        var response = await connection.PostAsync<UpdateColumnValueRequest, UpdateColumnValueResponse>(
            $"metadata-columns/{payload.ColumnServerId}/update_column_value/",
            new UpdateColumnValueRequest
            {
                Value = payload.Value,
                SampleIndices = payload.SampleIndices,
                ValueType = payload.ValueType,
                ExpectedUpdatedAt = payload.ExpectedUpdatedAt,
            },
            cancellationToken).ConfigureAwait(false);
        await StoreSentAsync(entryId, payload.ExpectedUpdatedAt, response.Column, cancellationToken).ConfigureAwait(false);
    }

    public async Task SendSampleValuesAsync(
        Guid entryId, BulkUpdateMetadataColumnValuesPayload payload, CancellationToken cancellationToken)
    {
        RequireServerColumn(payload.ColumnServerId);
        var response = await connection.PostAsync<BulkUpdateSampleValuesRequest, BulkUpdateSampleValuesResponse>(
            $"metadata-columns/{payload.ColumnServerId}/bulk_update_sample_values/",
            new BulkUpdateSampleValuesRequest
            {
                Updates = [.. payload.Updates.Select(update => new BulkUpdateSampleValueEntry { SampleIndex = update.SampleIndex, Value = update.Value })],
                ExpectedUpdatedAt = payload.ExpectedUpdatedAt,
            },
            cancellationToken).ConfigureAwait(false);
        await StoreSentAsync(entryId, payload.ExpectedUpdatedAt, response.Column, cancellationToken).ConfigureAwait(false);
    }

    public async Task SendColumnAsync(AddMetadataColumnPayload payload, CancellationToken cancellationToken)
    {
        using var context = connection.Notebook.CreateContext();
        var local = payload.LocalColumnServerId is { } localId
            ? await context.MetadataColumns.FindAsync([localId], cancellationToken).ConfigureAwait(false)
            : null;
        var template = payload.TemplateServerId ?? await FindTemplateIdAsync(payload, cancellationToken).ConfigureAwait(false);
        var response = await connection.PostAsync<AddColumnWithAutoReorderRequest, AddColumnWithAutoReorderResponse>(
            $"metadata-tables/{payload.TableServerId}/add_column_with_auto_reorder/",
            new AddColumnWithAutoReorderRequest
            {
                ColumnData = new AddColumnDataRequest
                {
                    Name = payload.Name,
                    Type = payload.Type,
                    OntologyType = payload.OntologyType,
                    Value = local?.Value ?? payload.Value,
                    TemplateId = template,
                },
            },
            cancellationToken).ConfigureAwait(false);
        await connection.SaveAsync(
            async save =>
            {
                await MetadataRows.StoreColumnAsync(save, payload.TableServerId, response.Column, cancellationToken).ConfigureAwait(false);
                if (payload.LocalColumnServerId is not { } replaced)
                {
                    return;
                }

                if (await save.MetadataColumns.FindAsync([replaced], cancellationToken).ConfigureAwait(false) is { } row)
                {
                    save.Remove(row);
                }

                await save.RemapMetadataColumnAsync(replaced, response.Column.Id, cancellationToken).ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(false);
    }

    public async Task TakeServerValuesAsync(Guid entryId, MetadataEdit edit, CancellationToken cancellationToken)
    {
        using var context = connection.Notebook.CreateContext();
        var table = edit.TableServerId ?? await context.MetadataColumns
            .Where(column => column.ServerId == edit.ColumnServerId)
            .Select(column => (long?)column.MetadataTableServerId)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (table is not > 0)
        {
            return;
        }

        var dto = await ReadTableAsync(table.Value, cancellationToken).ConfigureAwait(false);
        await connection.SaveAsync(
            async save => await MetadataRows.StoreColumnsAsync(
                save, dto.Id, dto.Columns, cancellationToken, await EditedColumnsAsync(save, entryId, cancellationToken).ConfigureAwait(false))
                .ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyDictionary<Guid, ConflictComparison>> CompareAsync(
        IEnumerable<OutboxEntry> entries, bool isOnline, CancellationToken cancellationToken)
    {
        var tables = new Dictionary<long, MetadataTableDto?>();
        var compared = new Dictionary<Guid, ConflictComparison>();
        foreach (var edit in entries.Where(entry => entry.Status == OutboxEntryStatus.Conflict && MetadataEdit.IsEdit(entry)).Select(MetadataEdit.From))
        {
            var (title, tableId, tableName) = await connection.ReadAsync(async context =>
            {
                var column = await context.MetadataColumns.FindAsync([edit.ColumnServerId], cancellationToken).ConfigureAwait(false);
                var id = edit.TableServerId ?? column?.MetadataTableServerId;
                var table = id is null ? null : await context.MetadataTables.FindAsync([id], cancellationToken).ConfigureAwait(false);
                return (column?.Title, id, table?.Name);
            }).ConfigureAwait(false);
            if (isOnline && tableId is > 0 && !tables.ContainsKey(tableId.Value))
            {
                tables[tableId.Value] = await TryReadTableAsync(tableId.Value, cancellationToken).ConfigureAwait(false);
            }

            var found = tableId is { } known ? tables.GetValueOrDefault(known) : null;
            compared[edit.Entry.Id] = found?.Columns.FirstOrDefault(column => column.Id == edit.ColumnServerId) is { } server
                ? ConflictComparison.Between(edit, server, found.Name, found.SampleCount)
                : ConflictComparison.WithoutServer(edit, title, tableName);
        }

        return compared;
    }

    private async Task<MetadataTableDto?> TryReadTableAsync(long tableServerId, CancellationToken cancellationToken)
    {
        try
        {
            return await ReadTableAsync(tableServerId, cancellationToken).ConfigureAwait(false);
        }
        catch (ApiException)
        {
            return null;
        }
    }

    public async Task<PaginatedResponse<MetadataTableDto>> FindTablesAsync(
        MetadataTableSearch search, int limit, CancellationToken cancellationToken)
    {
        var page = await connection.Client.GetAsync<PaginatedResponse<MetadataTableDto>>(
            "metadata-tables/",
            [new("limit", limit.ToString(CultureInfo.InvariantCulture)), .. search.Query()],
            cancellationToken: cancellationToken).ConfigureAwait(false);
        foreach (var table in page.Results)
        {
            tableNames[table.Id] = table.Name;
        }

        return page;
    }

    private async Task<MetadataTableDto> ReadTableAsync(long tableServerId, CancellationToken cancellationToken)
    {
        try
        {
            return await connection.GetAsync<MetadataTableDto>($"metadata-tables/{tableServerId}/", cancellationToken).ConfigureAwait(false);
        }
        catch (ApiHttpException problem) when (problem.StatusCode == HttpStatusCode.NotFound)
        {
            if (await FindSharedAsync(tableServerId, cancellationToken).ConfigureAwait(false) is { } shared)
            {
                return shared;
            }

            throw;
        }
    }

    private async Task<MetadataTableDto?> FindSharedAsync(long tableServerId, CancellationToken cancellationToken)
    {
        var name = tableNames.TryGetValue(tableServerId, out var listed)
            ? listed
            : await connection.ReadAsync(context => context.MetadataTables
                .Where(row => row.ServerId == tableServerId)
                .Select(row => row.Name)
                .FirstOrDefaultAsync(cancellationToken)).ConfigureAwait(false);
        return name is null
            ? null
            : (await connection.Client.GetAllAsync<MetadataTableDto>(
                "metadata-tables/", new MetadataTableSearch { Text = name, IncludesShared = true }.Query(), cancellationToken: cancellationToken)
                .ConfigureAwait(false)).FirstOrDefault(table => table.Id == tableServerId);
    }

    public async Task RefreshTableAsync(long tableServerId, Guid? jobClientId, CancellationToken cancellationToken)
    {
        if (tableServerId < 0)
        {
            return;
        }

        var dto = await ReadTableAsync(tableServerId, cancellationToken).ConfigureAwait(false);
        await connection.SaveAsync(
            async context =>
            {
                var edited = await EditedColumnsAsync(context, null, cancellationToken).ConfigureAwait(false);
                await MetadataRows.StoreTableAsync(context, dto, jobClientId, cancellationToken).ConfigureAwait(false);
                await MetadataRows.StoreColumnsAsync(context, dto.Id, dto.Columns, cancellationToken, edited).ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(false);
        await LearnSchemasAsync(tableServerId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<MetadataColumnTemplateDto>> FindTemplatesAsync(string columnName, CancellationToken cancellationToken) =>
    [
        .. (await connection.Client.GetAllAsync<MetadataColumnTemplateDto>(
            "column-templates/", [new("search", columnName)], cancellationToken: cancellationToken).ConfigureAwait(false))
            .Where(template => template.ColumnName.Equals(columnName, StringComparison.OrdinalIgnoreCase)),
    ];

    public async Task LearnSchemasAsync(long tableServerId, CancellationToken cancellationToken)
    {
        try
        {
            await ReadSchemasAsync(tableServerId, cancellationToken).ConfigureAwait(false);
        }
        catch (ApiException)
        {
        }
    }

    private async Task ReadSchemasAsync(long tableServerId, CancellationToken cancellationToken)
    {
        using var context = connection.Notebook.CreateContext();
        var unknown = (await context.MetadataColumns
            .Where(column => column.MetadataTableServerId == tableServerId && column.TemplateServerId != null)
            .Select(column => column.TemplateServerId!.Value)
            .Distinct()
            .Where(id => !context.ColumnTemplateSchemas.Any(known => known.TemplateServerId == id))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false)).ToHashSet();
        while (unknown.Count > 0)
        {
            var next = unknown.Min();
            unknown.Remove(next);
            var learned = await ReadSchemaAsync(next, cancellationToken).ConfigureAwait(false);
            await connection.SaveAsync(
                async save =>
                {
                    foreach (var (id, schema) in learned)
                    {
                        if (await save.ColumnTemplateSchemas.FindAsync([id], cancellationToken).ConfigureAwait(false) is { } row)
                        {
                            row.SchemaName = schema;
                        }
                        else
                        {
                            save.Add(new CachedColumnTemplateSchema { TemplateServerId = id, SchemaName = schema });
                        }
                    }
                },
                cancellationToken).ConfigureAwait(false);
            unknown.ExceptWith(learned.Keys);
        }
    }

    private async Task<Dictionary<long, string>> ReadSchemaAsync(long templateId, CancellationToken cancellationToken)
    {
        MetadataColumnTemplateDto template;
        try
        {
            template = await connection.GetAsync<MetadataColumnTemplateDto>($"column-templates/{templateId}/", cancellationToken).ConfigureAwait(false);
        }
        catch (ApiHttpException problem) when (problem.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden)
        {
            return [];
        }

        IReadOnlyList<MetadataColumnTemplateDto> related = template.Schema is { } schema
            ? await connection.GetAllAsync<MetadataColumnTemplateDto>("column-templates/", "schema_id", schema, cancellationToken).ConfigureAwait(false)
            : [];
        return related.Append(template).DistinctBy(row => row.Id).ToDictionary(row => row.Id, row => row.OwnSchema);
    }

    private async Task<long?> FindTemplateIdAsync(AddMetadataColumnPayload payload, CancellationToken cancellationToken) =>
        payload.SchemaName is not { } schema ? null
        : (await FindTemplatesAsync(payload.Name, cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(template => template.ColumnType == payload.Type && template.OwnSchema.Equals(schema, StringComparison.OrdinalIgnoreCase))?.Id;

    public async Task<IReadOnlyList<SamplePoolDto>> RefreshPoolsAsync(long tableServerId, CancellationToken cancellationToken)
    {
        if (tableServerId < 0)
        {
            return [];
        }

        var pools = await connection.GetAllAsync<SamplePoolDto>("sample-pools/", "metadata_table_id", tableServerId, cancellationToken)
            .ConfigureAwait(false);
        await connection.SaveAsync(context => MetadataRows.StorePoolsAsync(context, tableServerId, pools, cancellationToken), cancellationToken)
            .ConfigureAwait(false);
        return pools;
    }

    private static async Task<HashSet<long>> EditedColumnsAsync(NotebookContext context, Guid? except, CancellationToken cancellationToken)
    {
        var entries = await context.OutboxEntries.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. entries.Where(entry => entry.Id != except && MetadataEdit.IsEdit(entry)).Select(entry => MetadataEdit.From(entry).ColumnServerId)];
    }

    private static void RequireServerColumn(long columnServerId)
    {
        if (columnServerId < 0)
        {
            throw new ParentNotSyncedException();
        }
    }

    private Task StoreSentAsync(Guid entryId, string? expectedUpdatedAt, MetadataColumnDto dto, CancellationToken cancellationToken) =>
        connection.SaveAsync(
            async context =>
            {
                if (await context.MetadataColumns.FindAsync([dto.Id], cancellationToken).ConfigureAwait(false) is { } row)
                {
                    MetadataRows.ApplyValue(row, dto);
                }

                await context.RestampMetadataAsync(entryId, dto.Id, expectedUpdatedAt, dto.UpdatedAt, cancellationToken).ConfigureAwait(false);
            },
            cancellationToken);
}

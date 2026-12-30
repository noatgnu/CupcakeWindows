using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Sync;

public static class SessionAnnotationMetadata
{
    private const string DefaultTableName = "Bench values";

    public static async Task RecordValueAsync(
        NotebookContext context, Guid noteClientId, string columnName, string value, CancellationToken cancellationToken = default)
    {
        var name = columnName.Trim();
        if (name.Length == 0)
        {
            return;
        }

        var link = await context.SessionAnnotationMetadataLinks.FindAsync([noteClientId], cancellationToken).ConfigureAwait(false);
        if (link is null)
        {
            var note = await context.SessionAnnotations.FindAsync([noteClientId], cancellationToken).ConfigureAwait(false);
            await context.MetadataTables.Where(table => table.ServerId < 0).LoadAsync(cancellationToken).ConfigureAwait(false);
            var table = new CachedMetadataTable
            {
                ServerId = LocalId(context.MetadataTables.Local.Select(row => row.ServerId)),
                Name = note?.AnnotationText ?? DefaultTableName,
                CanEdit = true,
            };
            link = new CachedSessionAnnotationMetadataLink
            {
                SessionAnnotationClientId = noteClientId,
                MetadataTableServerId = table.ServerId,
            };
            context.AddRange(table, link);
        }

        var tableId = link.MetadataTableServerId;
        await context.MetadataColumns
            .Where(column => column.ServerId < 0 || column.MetadataTableServerId == tableId)
            .LoadAsync(cancellationToken)
            .ConfigureAwait(false);
        var columns = context.MetadataColumns.Local.Where(column => column.MetadataTableServerId == tableId).ToList();
        if (columns.FirstOrDefault(column => SameName(column.Name, name)) is { } existing)
        {
            existing.Value = value;
            return;
        }

        context.Add(new CachedMetadataColumn
        {
            ServerId = LocalId(context.MetadataColumns.Local.Select(column => column.ServerId)),
            MetadataTableServerId = tableId,
            Name = name,
            DisplayName = name,
            Type = "characteristics",
            ColumnPosition = columns.Select(column => column.ColumnPosition).DefaultIfEmpty(-1).Max() + 1,
            Value = value,
        });
    }

    internal static async Task<long?> ServerColumnIdAsync(
        NotebookContext context, Guid noteClientId, string columnName, CancellationToken cancellationToken)
    {
        var link = await context.SessionAnnotationMetadataLinks.FindAsync([noteClientId], cancellationToken).ConfigureAwait(false);
        if (link is null || link.MetadataTableServerId < 0)
        {
            return null;
        }

        var columns = await context.MetadataColumns
            .Where(column => column.MetadataTableServerId == link.MetadataTableServerId && column.ServerId > 0)
            .OrderBy(column => column.ServerId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return columns.FirstOrDefault(column => SameName(column.Name, columnName))?.ServerId;
    }

    internal static async Task LinkTableAsync(
        NotebookContext context, Guid noteClientId, long tableId, string? tableName, CancellationToken cancellationToken)
    {
        var link = await context.SessionAnnotationMetadataLinks.FindAsync([noteClientId], cancellationToken).ConfigureAwait(false);
        if (link is null)
        {
            context.Add(new CachedSessionAnnotationMetadataLink { SessionAnnotationClientId = noteClientId, MetadataTableServerId = tableId });
            return;
        }

        var previous = link.MetadataTableServerId;
        if (previous == tableId)
        {
            return;
        }

        link.MetadataTableServerId = tableId;
        if (previous > 0)
        {
            return;
        }

        foreach (var column in await context.MetadataColumns
            .Where(column => column.MetadataTableServerId == previous)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false))
        {
            column.MetadataTableServerId = tableId;
        }

        if (await context.MetadataTables.FindAsync([previous], cancellationToken).ConfigureAwait(false) is not { } local)
        {
            return;
        }

        if (await context.MetadataTables.FindAsync([tableId], cancellationToken).ConfigureAwait(false) is null)
        {
            context.Add(new CachedMetadataTable { ServerId = tableId, Name = tableName ?? local.Name, CanEdit = true });
        }

        context.Remove(local);
    }

    internal static async Task AdoptTableAsync(
        NotebookContext context, Guid noteClientId, MetadataTableDto dto, CancellationToken cancellationToken)
    {
        await LinkTableAsync(context, noteClientId, dto.Id, dto.Name, cancellationToken).ConfigureAwait(false);
        await MetadataRows.StoreTableAsync(context, dto, cancellationToken).ConfigureAwait(false);
        await context.MetadataColumns
            .Where(column => column.MetadataTableServerId == dto.Id)
            .LoadAsync(cancellationToken)
            .ConfigureAwait(false);
        var unsent = context.MetadataColumns.Local
            .Where(column => column.MetadataTableServerId == dto.Id && column.ServerId < 0)
            .ToList();
        await MetadataRows.StoreColumnsAsync(context, dto.Id, dto.Columns, cancellationToken).ConfigureAwait(false);
        foreach (var column in dto.Columns)
        {
            if (unsent.Find(local => SameName(local.Name, column.Name)) is not { } local)
            {
                continue;
            }

            unsent.Remove(local);
            context.Remove(local);
            var saved = await context.MetadataColumns.FindAsync([column.Id], cancellationToken).ConfigureAwait(false);
            saved!.Value = local.Value ?? saved.Value;
        }
    }

    private static bool SameName(string left, string right) => string.Equals(left.Trim(), right.Trim(), StringComparison.OrdinalIgnoreCase);

    private static long LocalId(IEnumerable<long> used) => Math.Min(used.DefaultIfEmpty(0).Min(), 0) - 1;
}

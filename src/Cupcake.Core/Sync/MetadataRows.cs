using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Sync;

internal static class MetadataRows
{
    public static Task StoreTableAsync(NotebookContext context, MetadataTableDto dto, CancellationToken cancellationToken) =>
        StoreTableAsync(context, dto, null, cancellationToken);

    public static async Task StoreTableAsync(
        NotebookContext context, MetadataTableDto dto, Guid? jobClientId, CancellationToken cancellationToken)
    {
        var row = await context.MetadataTables.FindAsync([dto.Id], cancellationToken).ConfigureAwait(false);
        if (row is null)
        {
            row = new CachedMetadataTable { ServerId = dto.Id, Name = dto.Name };
            context.Add(row);
        }

        row.Name = dto.Name;
        row.TableDescription = dto.Description;
        row.SampleCount = dto.SampleCount;
        row.Version = dto.Version;
        row.OwnerUsername = dto.OwnerUsername;
        row.LabGroupName = dto.LabGroupName;
        row.IsPublished = dto.IsPublished;
        row.IsLocked = dto.IsLocked;
        row.CanEdit = dto.CanEdit;
        row.InstrumentJobClientId = jobClientId ?? row.InstrumentJobClientId;
    }

    public static async Task StoreColumnsAsync(
        NotebookContext context, long tableId, IReadOnlyList<MetadataColumnDto> columns, CancellationToken cancellationToken,
        IReadOnlySet<long>? edited = null)
    {
        var ids = columns.Select(column => column.Id).ToHashSet();
        var cached = await context.MetadataColumns
            .Where(column => column.MetadataTableServerId == tableId && column.ServerId > 0)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        context.RemoveRange(cached.Where(column => !ids.Contains(column.ServerId)));
        foreach (var column in columns)
        {
            await StoreColumnAsync(context, tableId, column, cancellationToken, edited?.Contains(column.Id) != true).ConfigureAwait(false);
        }
    }

    public static async Task StoreColumnAsync(
        NotebookContext context, long tableId, MetadataColumnDto dto, CancellationToken cancellationToken, bool replacesValue = true)
    {
        var row = await context.MetadataColumns.FindAsync([dto.Id], cancellationToken).ConfigureAwait(false);
        if (row is null)
        {
            row = new CachedMetadataColumn { ServerId = dto.Id, MetadataTableServerId = tableId, Name = dto.Name, Type = dto.Type };
            context.Add(row);
            replacesValue = true;
        }

        row.MetadataTableServerId = tableId;
        row.Name = dto.Name;
        row.DisplayName = dto.DisplayName;
        row.Type = dto.Type;
        row.ColumnPosition = dto.ColumnPosition ?? row.ColumnPosition;
        row.Mandatory = dto.Mandatory;
        row.Hidden = dto.Hidden;
        row.Readonly = dto.Readonly;
        row.OntologyType = dto.OntologyType;
        row.OntologyOptions = [.. dto.OntologyOptions];
        row.PossibleDefaultValues = [.. dto.PossibleDefaultValues];
        row.ValidatorsJson = dto.ValidatorsJson;
        row.InputType = dto.InputType;
        row.Units = [.. dto.Units];
        row.CustomValidationRulesJson = dto.CustomValidationRulesJson;
        row.StaffOnly = dto.StaffOnly;
        if (replacesValue)
        {
            ApplyValue(row, dto);
        }
    }

    public static void ApplyValue(CachedMetadataColumn row, MetadataColumnDto dto)
    {
        row.Value = dto.Value;
        row.NotApplicable = dto.NotApplicable;
        row.NotAvailable = dto.NotAvailable;
        row.Modifiers = [.. dto.Modifiers.Select(modifier => new MetadataColumnModifier(modifier.Samples, modifier.Value))];
        row.UpdatedAt = dto.UpdatedAt;
    }
}

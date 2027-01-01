namespace Cupcake.Core.Networking.Dtos;

public sealed record MetadataTableTemplateDto
{
    public required long Id { get; init; }

    public required string Name { get; init; }

    public string? Description { get; init; }

    public string? OwnerUsername { get; init; }

    public required string Visibility { get; init; }

    public required bool IsDefault { get; init; }

    public required int ColumnCount { get; init; }

    public long? LabGroup { get; init; }

    public required bool CanEdit { get; init; }

    public required bool CanDelete { get; init; }

    public required IReadOnlyList<string> SchemaNames { get; init; }

    public IReadOnlyList<MetadataColumnDto>? UserColumns { get; init; }

    public string? CreatedAt { get; init; }

    public string? UpdatedAt { get; init; }
}

public sealed record CreateMetadataTableTemplateRequest
{
    public required string Name { get; init; }

    public string? Description { get; init; }

    public long? LabGroup { get; init; }

    public string Visibility { get; init; } = "private";
}

public sealed record CreateTableFromTemplateRequest
{
    public required string Name { get; init; }

    public required long TemplateId { get; init; }

    public string? Description { get; init; }

    public required int SampleCount { get; init; }

    public long? LabGroupId { get; init; }
}

public sealed record CreateMetadataTableTemplateFromSchemaRequest
{
    public required string Name { get; init; }

    public required IReadOnlyList<string> Schemas { get; init; }

    public string? Description { get; init; }

    public long? LabGroup { get; init; }

    public required string Visibility { get; init; }
}

public sealed record DuplicateMetadataTableTemplateRequest
{
    public required string Name { get; init; }

    public string? Description { get; init; }

    public required IReadOnlyList<long> UserColumnIds { get; init; }

    public string Visibility { get; init; } = "private";

    public long? LabGroup { get; init; }
}

public sealed record AddTemplateColumnRequest
{
    public required AddColumnDataRequest ColumnData { get; init; }

    public int? Position { get; init; }

    public bool? AutoReorder { get; init; }
}

public sealed record AddTemplateColumnResponse
{
    public required string Message { get; init; }

    public required MetadataColumnDto Column { get; init; }

    public bool? Reordered { get; init; }

    public IReadOnlyList<long>? SchemaIdsUsed { get; init; }
}

public sealed record RemoveTemplateColumnRequest
{
    public required long ColumnId { get; init; }
}

public sealed record ReorderTemplateColumnRequest
{
    public required long ColumnId { get; init; }

    public required int NewPosition { get; init; }
}

public sealed record DuplicateTemplateColumnRequest
{
    public required long ColumnId { get; init; }

    public string? NewName { get; init; }
}

public sealed record DuplicateTemplateColumnResponse
{
    public required string Message { get; init; }

    public required MetadataColumnDto Column { get; init; }
}

public sealed record SyncTemplateFromSchemasRequest
{
    public bool AddNew { get; init; } = true;

    public bool UpdateExisting { get; init; } = true;

    public bool RemoveOrphans { get; init; }
}

public sealed record SyncTemplateFromSchemasResponse
{
    public required string Message { get; init; }

    public required int Added { get; init; }

    public required int Updated { get; init; }

    public required int Removed { get; init; }

    public required IReadOnlyList<string> Errors { get; init; }

    public required IReadOnlyList<string> Schemas { get; init; }
}

public sealed record BulkDeleteTemplateColumnsRequest
{
    public required IReadOnlyList<long> ColumnIds { get; init; }
}

public sealed record BulkDeleteTemplateColumnsResponse
{
    public required string Message { get; init; }

    public required int DeletedCount { get; init; }
}

public sealed record BulkUpdateStaffOnlyRequest
{
    public required IReadOnlyList<long> ColumnIds { get; init; }

    public required bool StaffOnly { get; init; }
}

public sealed record BulkUpdateStaffOnlyResponse
{
    public required string Message { get; init; }

    public required int UpdatedCount { get; init; }
}

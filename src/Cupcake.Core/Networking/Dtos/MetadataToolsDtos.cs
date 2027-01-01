using System.Text.Json.Serialization;
using Cupcake.Core.Networking.Json;

namespace Cupcake.Core.Networking.Dtos;

public sealed record ValidationSchemaDto
{
    public required string Name { get; init; }

    public string? DisplayName { get; init; }

    public string? Description { get; init; }

    public int? ColumnCount { get; init; }

    public bool? UsableAlone { get; init; }

    [JsonIgnore]
    public string Title => !string.IsNullOrEmpty(DisplayName)
        ? DisplayName
        : string.Join(' ', Name.Split('-', StringSplitOptions.RemoveEmptyEntries).Select(word => char.ToUpperInvariant(word[0]) + word[1..]));
}

public sealed record TableValidationRequest
{
    public required long MetadataTableId { get; init; }

    public required IReadOnlyList<string> SchemaNames { get; init; }

    public required bool SkipOntology { get; init; }

    public required bool IncludePools { get; init; }

    public required bool ValidateSdrfFormat { get; init; }
}

public sealed record TaskQueuedResponse
{
    public string? TaskId { get; init; }

    public string? Message { get; init; }
}

public sealed record ValidationSummaryDto
{
    public int? TotalSchemas { get; init; }

    public int? PassedSchemas { get; init; }

    public int? FailedSchemas { get; init; }
}

public sealed record SchemaValidationResultDto
{
    public required string SchemaName { get; init; }

    public bool? Success { get; init; }

    public IReadOnlyList<string>? Errors { get; init; }

    public IReadOnlyList<string>? Warnings { get; init; }
}

public sealed record TableValidationResultDto
{
    public bool? Success { get; init; }

    public ValidationSummaryDto? Summary { get; init; }

    public IReadOnlyList<string>? Errors { get; init; }

    public IReadOnlyList<string>? Warnings { get; init; }

    public IReadOnlyList<SchemaValidationResultDto>? SchemaResults { get; init; }

    public string? MetadataTableName { get; init; }

    public string? ValidationTimestamp { get; init; }
}

public sealed record TableValidationTaskDto
{
    public required string Id { get; init; }

    public string? TaskType { get; init; }

    public long? MetadataTableId { get; init; }

    public required string Status { get; init; }

    public double? ProgressPercentage { get; init; }

    public string? ProgressDescription { get; init; }

    public string? ErrorMessage { get; init; }

    [JsonConverter(typeof(NullIfInvalidConverter<TableValidationResultDto>))]
    public TableValidationResultDto? Result { get; init; }

    [JsonIgnore]
    public bool IsFinished => Status.ToUpperInvariant() is "SUCCESS" or "FAILURE" or "CANCELLED";
}

public sealed record ServerSchemaDto
{
    public required long Id { get; init; }

    public required string Name { get; init; }

    public string? DisplayName { get; init; }

    public bool? UsableAlone { get; init; }

    [JsonIgnore]
    public string Title => string.IsNullOrEmpty(DisplayName) ? Name : DisplayName;
}

public sealed record ReorderBySchemaRequest
{
    public required IReadOnlyList<long> SchemaIds { get; init; }
}

public sealed record ColumnOverrideFileHeader
{
    [JsonPropertyName("fileColIndex")]
    public required int FileColIndex { get; init; }

    [JsonPropertyName("header")]
    public required string Header { get; init; }
}

public sealed record ColumnOverrideTableColumn
{
    [JsonPropertyName("columnId")]
    public required long ColumnId { get; init; }

    [JsonPropertyName("columnName")]
    public required string ColumnName { get; init; }

    [JsonPropertyName("columnPosition")]
    public int? ColumnPosition { get; init; }
}

public sealed record ColumnOverrideMappingEntry
{
    [JsonPropertyName("fileColIndex")]
    public required int FileColIndex { get; init; }

    [JsonPropertyName("columnId")]
    public long? ColumnId { get; init; }
}

public sealed record ColumnOverrideSuggestion
{
    [JsonPropertyName("fileHeaders")]
    public required IReadOnlyList<ColumnOverrideFileHeader> FileHeaders { get; init; }

    [JsonPropertyName("tableColumns")]
    public required IReadOnlyList<ColumnOverrideTableColumn> TableColumns { get; init; }

    [JsonPropertyName("suggestedMapping")]
    public required IReadOnlyList<ColumnOverrideMappingEntry> SuggestedMapping { get; init; }

    [JsonPropertyName("fileRowCount")]
    public int? FileRowCount { get; init; }

    [JsonPropertyName("tableSampleCount")]
    public int? TableSampleCount { get; init; }
}

public sealed record ColumnOverrideModifier
{
    [JsonPropertyName("samples")]
    public string? Samples { get; init; }

    [JsonPropertyName("value")]
    public string? Value { get; init; }
}

public sealed record ColumnOverrideMatchedColumn
{
    [JsonPropertyName("columnName")]
    public string? ColumnName { get; init; }

    [JsonPropertyName("fileHeader")]
    public string? FileHeader { get; init; }

    [JsonPropertyName("currentValue")]
    public string? CurrentValue { get; init; }

    [JsonPropertyName("newValue")]
    public string? NewValue { get; init; }

    [JsonPropertyName("newModifiers")]
    public IReadOnlyList<ColumnOverrideModifier>? NewModifiers { get; init; }
}

public sealed record ColumnOverrideNewColumn
{
    [JsonPropertyName("fileHeader")]
    public string? FileHeader { get; init; }

    [JsonPropertyName("newValue")]
    public string? NewValue { get; init; }

    [JsonPropertyName("newModifiers")]
    public IReadOnlyList<ColumnOverrideModifier>? NewModifiers { get; init; }

    [JsonPropertyName("warning")]
    public string? Warning { get; init; }
}

public sealed record ColumnOverridePreview
{
    [JsonPropertyName("columnsMatched")]
    [DefaultIfNull]
    public IReadOnlyList<ColumnOverrideMatchedColumn> ColumnsMatched { get; init; } = [];

    [JsonPropertyName("columnsToAdd")]
    [DefaultIfNull]
    public IReadOnlyList<ColumnOverrideNewColumn> ColumnsToAdd { get; init; } = [];

    [JsonPropertyName("warnings")]
    [DefaultIfNull]
    public IReadOnlyList<string> Warnings { get; init; } = [];

    [JsonPropertyName("sampleCountMismatch")]
    public bool? SampleCountMismatch { get; init; }

    [JsonPropertyName("fileRowCount")]
    public int? FileRowCount { get; init; }
}

public sealed record ColumnOverrideCommitResult
{
    [JsonPropertyName("message")]
    public string? Message { get; init; }

    [JsonPropertyName("columnsUpdated")]
    public int? ColumnsUpdated { get; init; }

    [JsonPropertyName("columnsAdded")]
    public int? ColumnsAdded { get; init; }

    [JsonPropertyName("warnings")]
    public IReadOnlyList<string>? Warnings { get; init; }
}

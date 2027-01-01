using System.Text.Json.Serialization;
using Cupcake.Core.Networking.Json;

namespace Cupcake.Core.Networking.Dtos;

public sealed record MetadataColumnModifierDto
{
    public required string Samples { get; init; }

    public required string Value { get; init; }
}

public sealed record MetadataColumnDto
{
    public required long Id { get; init; }

    public required string Name { get; init; }

    public string? DisplayName { get; init; }

    public required string Type { get; init; }

    public long? Template { get; init; }

    public int? ColumnPosition { get; init; }

    public string? Value { get; init; }

    public required bool NotApplicable { get; init; }

    public required bool NotAvailable { get; init; }

    public required bool Mandatory { get; init; }

    public required bool Hidden { get; init; }

    public required bool Readonly { get; init; }

    public string? OntologyType { get; init; }

    [JsonConverter(typeof(StringListOrEmptyConverter))]
    public IReadOnlyList<string> OntologyOptions { get; init; } = [];

    [JsonConverter(typeof(StringItemsConverter))]
    public IReadOnlyList<string> PossibleDefaultValues { get; init; } = [];

    [JsonPropertyName("validators")]
    [JsonConverter(typeof(RawJsonArrayConverter))]
    public string? ValidatorsJson { get; init; }

    public string? InputType { get; init; }

    [JsonConverter(typeof(StringListOrEmptyConverter))]
    public IReadOnlyList<string> Units { get; init; } = [];

    [JsonPropertyName("custom_validation_rules")]
    [JsonConverter(typeof(RawJsonObjectConverter))]
    public string? CustomValidationRulesJson { get; init; }

    public required bool StaffOnly { get; init; }

    [DefaultIfNull]
    public IReadOnlyList<MetadataColumnModifierDto> Modifiers { get; init; } = [];

    public string? UpdatedAt { get; init; }
}

public sealed record UpdateMetadataColumnRequest
{
    public string? Name { get; init; }

    public string? Type { get; init; }

    public int? ColumnPosition { get; init; }

    public bool? Mandatory { get; init; }

    public bool? Hidden { get; init; }

    public bool? Readonly { get; init; }

    public bool? StaffOnly { get; init; }

    public string? OntologyType { get; init; }
}

public sealed record MetadataTableDto
{
    public required long Id { get; init; }

    public required string Name { get; init; }

    public string? Description { get; init; }

    public required int SampleCount { get; init; }

    public required string Version { get; init; }

    public long? Owner { get; init; }

    public string? OwnerUsername { get; init; }

    public long? LabGroup { get; init; }

    public string? LabGroupName { get; init; }

    public required bool IsPublished { get; init; }

    [DefaultIfNull]
    public bool IsLocked { get; init; } = false;

    [DefaultIfNull]
    public int ColumnCount { get; init; } = 0;

    public string? SampleRange { get; init; }

    public required bool CanEdit { get; init; }

    public bool? CanDelete { get; init; }

    public required IReadOnlyList<MetadataColumnDto> Columns { get; init; }

    public string? ShareToken { get; init; }
}

public sealed record CreateMetadataFromTemplateResponse
{
    public required string Message { get; init; }

    public required MetadataTableDto MetadataTable { get; init; }

    public required long JobId { get; init; }
}

public sealed record UpdateMetadataTableRequest
{
    public string? Name { get; init; }

    public string? Description { get; init; }

    public int? SampleCount { get; init; }

    public bool? SampleCountConfirmed { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public long? LabGroup { get; init; }

    public bool? IsPublished { get; init; }

    public bool? IsLocked { get; init; }
}

public sealed record CreateMetadataFromTemplateRequest
{
    public required long TemplateId { get; init; }

    public int? SampleCount { get; init; }

    public long? LabGroupId { get; init; }
}

public sealed record UpdateColumnValueRequest
{
    public required string Value { get; init; }

    public IReadOnlyList<int>? SampleIndices { get; init; }

    public ColumnValueUpdateType ValueType { get; init; } = ColumnValueUpdateType.Default;

    public string? ExpectedUpdatedAt { get; init; }
}

public sealed record UpdateColumnValueResponse
{
    public required MetadataColumnDto Column { get; init; }
}

public sealed record UnimodFullData
{
    public string? Accession { get; init; }

    public string? Name { get; init; }

    public string? Definition { get; init; }

    public string? DeltaMonoMass { get; init; }

    public string? DeltaComposition { get; init; }

    [DefaultIfNull]
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Specifications { get; init; } = new Dictionary<string, IReadOnlyDictionary<string, string>>();
}

public sealed record TaxonomyFullData
{
    public int? TaxId { get; init; }

    public string? ScientificName { get; init; }

    public string? CommonName { get; init; }

    public string? Synonyms { get; init; }

    public string? Rank { get; init; }
}

public sealed record SpeciesFullData
{
    public string? Code { get; init; }

    public int? Taxon { get; init; }

    public string? OfficialName { get; init; }

    public string? CommonName { get; init; }

    public string? Synonym { get; init; }
}

public sealed record ChebiFullData
{
    public string? Identifier { get; init; }

    public string? Name { get; init; }

    public string? Definition { get; init; }

    public string? Synonyms { get; init; }

    public string? Formula { get; init; }

    public double? Mass { get; init; }

    public int? Charge { get; init; }

    public string? Inchi { get; init; }

    public string? Smiles { get; init; }

    public string? ParentTerms { get; init; }

    public string? Roles { get; init; }
}

public sealed record SubcellularLocationFullData
{
    public string? LocationIdentifier { get; init; }

    public string? TopologyIdentifier { get; init; }

    public string? OrientationIdentifier { get; init; }

    public string? Accession { get; init; }

    public string? Definition { get; init; }

    public string? Synonyms { get; init; }
}

public sealed record OntologySuggestionsResponse
{
    public required IReadOnlyList<OntologySuggestionDto> Suggestions { get; init; }
}

public sealed record MetadataColumnTemplateDto
{
    public required long Id { get; init; }

    public required string Name { get; init; }

    public string? Description { get; init; }

    public required string ColumnName { get; init; }

    public required string ColumnType { get; init; }

    public string? OntologyType { get; init; }

    public string? DefaultValue { get; init; }

    public int? DefaultPosition { get; init; }

    public string? Category { get; init; }

    public long? Schema { get; init; }

    public string? SchemaName { get; init; }

    public string? SourceSchema { get; init; }

    [JsonIgnore]
    public string OwnSchema => string.IsNullOrEmpty(SourceSchema) ? SchemaName ?? "" : SourceSchema;

    public required bool IsSystemTemplate { get; init; }

    public required string Visibility { get; init; }

    public long? LabGroup { get; init; }

    public string? LabGroupName { get; init; }

    public required bool CanEdit { get; init; }

    public required bool CanDelete { get; init; }

    [DefaultIfNull(true)]
    public bool EnableTypeahead { get; init; } = true;

    [DefaultIfNull]
    public bool NotAvailable { get; init; } = false;

    [DefaultIfNull(true)]
    public bool ExcelValidation { get; init; } = true;

    [DefaultIfNull]
    public IReadOnlyList<string> Tags { get; init; } = [];
}

public sealed record GroupedColumnTemplateDto
{
    public required string ColumnName { get; init; }

    public required string ColumnType { get; init; }

    public required int SchemaCount { get; init; }

    public required IReadOnlyList<string> Schemas { get; init; }

    public required IReadOnlyList<long> TemplateIds { get; init; }

    public MetadataColumnTemplateDto? SampleTemplate { get; init; }
}

public sealed record CreateColumnTemplateRequest
{
    public required string Name { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? Description { get; init; }

    public required string ColumnName { get; init; }

    public required string ColumnType { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? OntologyType { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? DefaultValue { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public int? DefaultPosition { get; init; }

    public string Visibility { get; init; } = "private";

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public long? LabGroup { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? Category { get; init; }

    public bool EnableTypeahead { get; init; } = true;

    public bool NotAvailable { get; init; }

    public bool ExcelValidation { get; init; } = true;

    public IReadOnlyList<string> Tags { get; init; } = [];
}

public sealed record MetadataColumnTemplateShareDto
{
    public required long Id { get; init; }

    public required long Template { get; init; }

    public required long User { get; init; }

    public required string UserUsername { get; init; }

    public long? SharedBy { get; init; }

    public string? SharedByUsername { get; init; }

    public required string PermissionLevel { get; init; }

    public string? SharedAt { get; init; }
}

public sealed record ShareColumnTemplateRequest
{
    public required long UserId { get; init; }

    public required string PermissionLevel { get; init; }
}

public sealed record ShareColumnTemplateResponse
{
    public required string Message { get; init; }

    public required long ShareId { get; init; }

    public required string User { get; init; }

    public required string PermissionLevel { get; init; }
}

public sealed record UnshareColumnTemplateRequest
{
    public required long UserId { get; init; }
}

public sealed record UnshareColumnTemplateResponse
{
    public required string Message { get; init; }
}

public sealed record AddColumnDataRequest
{
    public required string Name { get; init; }

    public required string Type { get; init; }

    public string? OntologyType { get; init; }

    public string? Value { get; init; }

    public long? TemplateId { get; init; }
}

public sealed record AddColumnWithAutoReorderRequest
{
    public required AddColumnDataRequest ColumnData { get; init; }
}

public sealed record AddColumnWithAutoReorderResponse
{
    public required string Message { get; init; }

    public required MetadataColumnDto Column { get; init; }
}

public sealed record RemoveColumnRequest
{
    public required long ColumnId { get; init; }
}

public sealed record RemoveColumnResponse
{
    public required string Message { get; init; }
}

public sealed record BulkUpdateSampleValueEntry
{
    public required int SampleIndex { get; init; }

    public required string Value { get; init; }
}

public sealed record BulkUpdateSampleValuesRequest
{
    public required IReadOnlyList<BulkUpdateSampleValueEntry> Updates { get; init; }

    public string? ExpectedUpdatedAt { get; init; }
}

public sealed record BulkUpdateSampleValuesResponse
{
    public required string Message { get; init; }

    public required int UpdatedCount { get; init; }

    public required int FailedCount { get; init; }

    public required MetadataColumnDto Column { get; init; }
}

public sealed record ReplaceColumnValueRequest
{
    public required string OldValue { get; init; }

    public required string NewValue { get; init; }

    public bool UpdatePools { get; init; } = true;
}

public sealed record ReplaceColumnValueResponse
{
    public required string Message { get; init; }

    public required string OldValue { get; init; }

    public required string NewValue { get; init; }

    public required bool DefaultValueUpdated { get; init; }

    public required int ModifiersMerged { get; init; }

    public required int ModifiersDeleted { get; init; }

    public required int SamplesRevertedToDefault { get; init; }

    public required int PoolColumnsUpdated { get; init; }
}

public sealed record AutofillVariationSpec
{
    public required long ColumnId { get; init; }

    public required string Type { get; init; }

    public int? Start { get; init; }

    public int? End { get; init; }

    public int? Step { get; init; }

    public IReadOnlyList<string>? Values { get; init; }

    public string? Pattern { get; init; }

    public int? Count { get; init; }

    public static AutofillVariationSpec Range(long columnId, int start, int end, int step = 1) =>
        new() { ColumnId = columnId, Type = "range", Start = start, End = end, Step = step };

    public static AutofillVariationSpec List(long columnId, IReadOnlyList<string> values) =>
        new() { ColumnId = columnId, Type = "list", Values = values };

    public static AutofillVariationSpec ForPattern(long columnId, string pattern, int count) =>
        new() { ColumnId = columnId, Type = "pattern", Pattern = pattern, Count = count };
}

public sealed record AdvancedAutofillResponse
{
    public string? Status { get; init; }

    public int? SamplesModified { get; init; }

    public int? ColumnsModified { get; init; }

    public int? VariationsCombinations { get; init; }

    public string? Strategy { get; init; }
}

public sealed class ShareTokenResponse
{
    public required string ShareToken { get; init; }
}

public sealed record RemoveSamplesRequest
{
    public required IReadOnlyList<int> SampleIndices { get; init; }
}

public sealed record SamplesRemovedResponse
{
    public required int OldSampleCount { get; init; }

    public required int NewSampleCount { get; init; }

    public required IReadOnlyList<int> Removed { get; init; }
}

public sealed record CreateMetadataTableRequest
{
    public required string Name { get; init; }

    public required int SampleCount { get; init; }
}

public sealed record SdrfImportResponse
{
    public string? Message { get; init; }

    public int? CreatedColumns { get; init; }

    public int? CreatedPools { get; init; }

    public int? SampleRows { get; init; }
}

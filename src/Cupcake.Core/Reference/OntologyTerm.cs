namespace Cupcake.Core.Reference;

public sealed class OntologyTerm
{
    public long Id { get; init; }

    public required string Database { get; init; }

    public required string Title { get; init; }

    public string? CommonName { get; init; }

    public string? Accession { get; init; }

    public string? Definition { get; init; }

    public string? Synonyms { get; init; }

    public string? RelatedTerms { get; init; }

    public string? Kind { get; init; }

    public string? Details { get; init; }

    public string SearchText { get; init; } = "";
}

public sealed class OfflineColumnTemplate
{
    public long Id { get; init; }

    public required string Name { get; init; }

    public required string ColumnName { get; init; }

    public required string ColumnType { get; init; }

    public string? DefaultValue { get; init; }

    public string? OntologyType { get; init; }

    public string? OntologyOptions { get; init; }

    public string? OntologyFilters { get; init; }

    public string? InputType { get; init; }

    public string? Units { get; init; }

    public string? PossibleDefaultValues { get; init; }

    public string? SourceSchema { get; init; }
}

public sealed class OfflineSchema
{
    public required string Name { get; init; }

    public string? DisplayName { get; init; }

    public string? Description { get; init; }

    public string? Version { get; init; }

    public string? ExtendsSchema { get; init; }

    public bool UsableAlone { get; init; }

    public string? Layer { get; init; }

    public string? ColumnsJson { get; init; }
}

public sealed class ReferenceImport
{
    public required string Database { get; init; }

    public DateTimeOffset ImportedAt { get; set; }

    public int RowCount { get; set; }
}

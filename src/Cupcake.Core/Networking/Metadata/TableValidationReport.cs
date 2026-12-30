using Cupcake.Core.Networking.Dtos;

namespace Cupcake.Core.Networking.Metadata;

public sealed record SchemaValidationResult(
    string SchemaName,
    bool Success,
    IReadOnlyList<ValidationIssue> Errors,
    IReadOnlyList<ValidationIssue> Warnings);

public sealed record TableValidationReport
{
    private TableValidationReport(TableValidationResultDto result)
    {
        Schemas =
        [
            .. (result.SchemaResults ?? []).Select(entry => new SchemaValidationResult(
                entry.SchemaName,
                entry.Success ?? false,
                ParseAll(entry.Errors, entry.SchemaName),
                ParseAll(entry.Warnings, entry.SchemaName))),
        ];
        GeneralErrors = Schemas.Count == 0 ? ParseAll(result.Errors, null) : [];
        GeneralWarnings = Schemas.Count == 0 ? ParseAll(result.Warnings, null) : [];
        Success = result.Success ?? (Schemas.Count > 0 && Schemas.All(schema => schema.Success));
        TotalSchemas = result.Summary?.TotalSchemas ?? Schemas.Count;
        PassedSchemas = result.Summary?.PassedSchemas ?? Schemas.Count(schema => schema.Success);
        FailedSchemas = result.Summary?.FailedSchemas ?? Schemas.Count(schema => !schema.Success);
        TableName = result.MetadataTableName;
        Timestamp = result.ValidationTimestamp;
    }

    public bool Success { get; }

    public int TotalSchemas { get; }

    public int PassedSchemas { get; }

    public int FailedSchemas { get; }

    public IReadOnlyList<SchemaValidationResult> Schemas { get; }

    public IReadOnlyList<ValidationIssue> GeneralErrors { get; }

    public IReadOnlyList<ValidationIssue> GeneralWarnings { get; }

    public string? TableName { get; }

    public string? Timestamp { get; }

    public int ErrorCount => GeneralErrors.Count + Schemas.Sum(schema => schema.Errors.Count);

    public int WarningCount => GeneralWarnings.Count + Schemas.Sum(schema => schema.Warnings.Count);

    public static TableValidationReport? From(TableValidationResultDto? result) =>
        result is null ? null : new TableValidationReport(result);

    private static IReadOnlyList<ValidationIssue> ParseAll(IReadOnlyList<string>? messages, string? schema) =>
        [.. (messages ?? []).Select((message, index) => ValidationIssue.Parse(message, schema, index))];
}

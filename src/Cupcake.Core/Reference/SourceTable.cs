using System.Data.Common;
using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Cupcake.Core.Reference;

internal sealed class SourceTableException(Exception inner) : Exception(inner.Message, inner);

internal static class SourceTable
{
    public static string[] TermColumns { get; } =
    [
        nameof(OntologyTerm.Database), nameof(OntologyTerm.Title), nameof(OntologyTerm.CommonName), nameof(OntologyTerm.Accession),
        nameof(OntologyTerm.Definition), nameof(OntologyTerm.Synonyms), nameof(OntologyTerm.RelatedTerms), nameof(OntologyTerm.Kind),
        nameof(OntologyTerm.Details), nameof(OntologyTerm.SearchText),
    ];

    public static string[] TemplateColumns { get; } =
    [
        nameof(OfflineColumnTemplate.Id), nameof(OfflineColumnTemplate.Name), nameof(OfflineColumnTemplate.ColumnName),
        nameof(OfflineColumnTemplate.ColumnType), nameof(OfflineColumnTemplate.DefaultValue), nameof(OfflineColumnTemplate.OntologyType),
        nameof(OfflineColumnTemplate.OntologyOptions), nameof(OfflineColumnTemplate.OntologyFilters), nameof(OfflineColumnTemplate.InputType),
        nameof(OfflineColumnTemplate.Units), nameof(OfflineColumnTemplate.PossibleDefaultValues), nameof(OfflineColumnTemplate.SourceSchema),
    ];

    public static string[] SchemaColumns { get; } =
    [
        nameof(OfflineSchema.Name), nameof(OfflineSchema.DisplayName), nameof(OfflineSchema.Description), nameof(OfflineSchema.Version),
        nameof(OfflineSchema.ExtendsSchema), nameof(OfflineSchema.UsableAlone), nameof(OfflineSchema.Layer), nameof(OfflineSchema.ColumnsJson),
    ];

    public static IEnumerable<object?[]?> Read(string file, string database)
    {
        var (table, order, read) = LayoutFor(database);
        using var connection = new SqliteConnection(
            new SqliteConnectionStringBuilder { DataSource = file, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT * FROM \"{table}\" ORDER BY \"{order}\" COLLATE NOCASE";
        using var reader = Guard(() =>
        {
            connection.Open();
            return command.ExecuteReader();
        });
        var row = new SourceRow(
            reader, Enumerable.Range(0, reader.FieldCount).ToDictionary(reader.GetName, index => index, StringComparer.OrdinalIgnoreCase));
        while (Guard(reader.Read))
        {
            yield return row[order] is null ? null : read(row);
        }
    }

    private static (string Table, string Order, Func<SourceRow, object?[]?> Read) LayoutFor(string database)
    {
        switch (database)
        {
            case ReferenceTables.ColumnTemplates:
                return ("column_template", "id", TemplateOf);
            case ReferenceTables.Schemas:
                return ("schema", "name", SchemaOf);
            default:
                var terms = ReferenceTables.Terms.First(table => table.Key == database);
                return (database, terms.Order, row => terms.Read!(row) is { } term
                    ? [term.Database, term.Title, term.CommonName, term.Accession, term.Definition, term.Synonyms, term.RelatedTerms, term.Kind, term.Details, term.SearchText]
                    : null);
        }
    }

    private static object?[]? TemplateOf(SourceRow row) =>
        row["column_name"] is { } column && row["column_type"] is { } type
            ?
            [
                long.Parse(row["id"]!, CultureInfo.InvariantCulture), row["name"] ?? column, column, type, row["default_value"], row["ontology_type"],
                row["ontology_options"], row["custom_ontology_filters"], row["input_type"], row["units"], row["possible_default_values"], row["source_schema"],
            ]
            : null;

    private static object?[] SchemaOf(SourceRow row) =>
    [
        row["name"], row["display_name"], row["description"], row["version"], row["extends"], row["usable_alone"] is null or "1", row["layer"], row["columns_json"],
    ];

    private static T Guard<T>(Func<T> read)
    {
        try
        {
            return read();
        }
        catch (DbException exception)
        {
            throw new SourceTableException(exception);
        }
    }
}

using System.Text.Json;

namespace Cupcake.Core.Reference;

public static class OntologyNames
{
    public static IReadOnlyList<OntologySource> For(string ontology, string columnName, string? filters = null)
    {
        var column = columnName.ToLowerInvariant();
        return ontology.Trim().ToLowerInvariant() switch
        {
            "ncbitaxon" => [new(ReferenceTables.Species), new(ReferenceTables.Taxonomy)],
            "cl" => [new("cell_ontology")],
            "mondo" => [new("human_disease"), new("mondo")],
            "pride" => [Vocabulary("sample attribute")],
            "clo" => [Vocabulary("cell line")],
            "hancestro" => [Vocabulary("ancestral category")],
            "pato" => [Vocabulary("sex")],
            "efo" => [Vocabulary(Hinted(("cell line", "cell line"), ("developmental stage", "developmental stage"), ("enrichment", "enrichment process")))],
            "psi-ms" => [new("psi_ms")],
            "ms" =>
            [
                Vocabulary(Hinted(
                    ("instrument", "instrument"), ("analyzer", "mass analyzer type"), ("cleavage", "cleavage agent"),
                    ("dissociation", "dissociation method"), ("reduction", "reduction reagent"), ("alkylation", "alkylation reagent"))),
            ],
            var key when ReferenceTables.Terms.Any(table => table.Key == key) => [new(key, FilterFor(key, filters))],
            _ => [],
        };

        string? Hinted(params (string Word, string Kind)[] hints) =>
            hints.FirstOrDefault(hint => column.Contains(hint.Word, StringComparison.Ordinal)).Kind;
    }

    private static OntologySource Vocabulary(string? kind) => new(ReferenceTables.MassSpectrometry, kind);

    private static string? FilterFor(string database, string? filters)
    {
        if (string.IsNullOrWhiteSpace(filters))
        {
            return null;
        }

        try
        {
            var known = JsonSerializer.Deserialize<JsonElement>(filters);
            return known.ValueKind == JsonValueKind.Object
                && known.TryGetProperty(database, out var filter) && filter.ValueKind == JsonValueKind.Object
                && filter.TryGetProperty("term_type", out var kind) && kind.ValueKind == JsonValueKind.String
                    ? kind.GetString()
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

using System.Globalization;
using System.Text.Json;

namespace Cupcake.Core.Reference;

internal sealed record TermTable(string Key, string Name, string Order, Func<SourceRow, OntologyTerm?>? Read = null);

public static class ReferenceTables
{
    public const string ColumnTemplates = "system";
    public const string Schemas = "sdrf";
    internal const string Species = "species";
    internal const string Unimod = "unimod";
    internal const string MassSpectrometry = "ms_unique_vocabularies";
    internal const string Taxonomy = "ncbi_taxonomy";
    internal const string Compounds = "chebi";
    internal const string SubcellularLocation = "subcellular_location";

    internal static IReadOnlyList<TermTable> Terms { get; } =
    [
        new("tissue", "Tissue", "identifier", row => Term(
            row, "tissue", row["identifier"], row["accession"], synonyms: row["synonyms"], related: row["cross_references"],
            searched: ["identifier", "accession", "synonyms"])),
        new(Species, "Species", "code", row => Term(
            row, Species, row["official_name"] ?? row["common_name"] ?? row["code"], row["code"],
            synonyms: Joined(row["common_name"], row["synonym"]), kind: row["taxon"],
            searched: ["code", "official_name", "common_name", "synonym"])),
        new("human_disease", "Human Disease", "identifier", row => Term(
            row, "human_disease", row["identifier"], row["accession"], row["definition"], row["synonyms"], row["keywords"], row["acronym"],
            searched: ["identifier", "acronym", "accession", "synonyms", "keywords"])),
        new(SubcellularLocation, "Subcellular Location", "accession", row => Term(
            row, SubcellularLocation, row["location_identifier"] ?? row["accession"], row["accession"], row["definition"], row["synonyms"],
            details: Pairs(
                ("Topology", row["topology_identifier"]), ("Orientation", row["orientation_identifier"]), ("Gene Ontology", row["gene_ontology"]),
                ("Links", row["links"]), ("Annotation", row["annotation"]), ("References", row["references"])),
            searched: ["accession", "location_identifier", "synonyms", "keyword"])),
        new(Unimod, "Unimod (PTMs)", "accession", row => Term(
            row, Unimod, row["name"] ?? row["accession"], row["accession"], row["definition"], details: row["additional_data"],
            searched: ["accession", "name"])),
        new(MassSpectrometry, "MS Unique Vocabularies", "accession", row => Term(
            row, MassSpectrometry, row["name"] ?? row["accession"], row["accession"], row["definition"], kind: row["term_type"],
            searched: ["accession", "name"])),
        new(Taxonomy, "NCBI Taxonomy", "tax_id", row => Term(
            row, Taxonomy, row["scientific_name"] ?? $"Tax ID {row["tax_id"]}", null, synonyms: row["synonyms"], kind: row["rank"],
            commonName: row["common_name"], details: Pairs(("Parent Taxon ID", row["parent_tax_id"])),
            searched: ["scientific_name", "common_name", "synonyms", "tax_id"])),
        new(Compounds, "ChEBI Compounds", "identifier", row => Term(
            row, Compounds, row["name"] ?? row["identifier"], row["identifier"], row["definition"], row["synonyms"],
            details: Pairs(
                ("Formula", row["formula"]), ("Mass", row["mass"]), ("Charge", row["charge"]), ("InChI", row["inchi"]), ("SMILES", row["smiles"])),
            searched: ["identifier", "name", "synonyms", "formula"])),
        Listed("mondo", "MONDO Disease"),
        Listed("uberon", "Uberon Anatomy"),
        new("cell_ontology", "Cell Ontology", "identifier", row => Term(
            row, "cell_ontology", row["name"] ?? row["identifier"], row["accession"] ?? row["identifier"], row["definition"], row["synonyms"],
            row["parent_terms"], searched: ["identifier", "name", "synonyms", "accession"])),
        Listed("psi_ms", "PSI-MS"),
        Listed("bto", "BRENDA Tissue Ontology"),
        Listed("doid", "Disease Ontology"),
        new("protocols_io_reagent", "protocols.io Reagent", ""),
        new("protocols_io_unit", "protocols.io Unit", ""),
    ];

    public static string NameOf(string database) => database switch
    {
        ColumnTemplates => "Column Templates",
        Schemas => "SDRF Schemas",
        _ => Terms.FirstOrDefault(table => table.Key == database)?.Name ?? database,
    };

    internal static bool CanImport(string database) =>
        database is ColumnTemplates or Schemas || Terms.Any(table => table.Key == database && table.Read is not null);

    private static TermTable Listed(string key, string name) => new(key, name, "identifier", row => Term(
        row, key, row["name"] ?? row["identifier"], row["identifier"], row["definition"], row["synonyms"], row["parent_terms"], row["category"],
        searched: ["identifier", "name", "synonyms"]));

    private static OntologyTerm? Term(
        SourceRow row, string database, string? title, string? accession, string? definition = null, string? synonyms = null, string? related = null,
        string? kind = null, string? commonName = null, string? details = null, string[]? searched = null) => title is null
        ? null
        : new OntologyTerm
        {
            Database = database, Title = title, CommonName = commonName, Accession = accession, Definition = definition, Synonyms = synonyms,
            RelatedTerms = related, Kind = kind, Details = details,
            SearchText = OntologySearch.TextOf(searched!.Select(column => row[column])),
        };

    private static string? Joined(params string?[] parts) =>
        string.Join(", ", parts.Where(part => part is not null)) is { Length: > 0 } text ? text : null;

    internal static string? Pairs(params (string Label, string? Value)[] pairs) =>
        pairs.Where(pair => pair.Value is not null).ToDictionary(pair => pair.Label, pair => pair.Value) is { Count: > 0 } known
            ? JsonSerializer.Serialize(known)
            : null;
}

internal sealed class SourceRow(System.Data.Common.DbDataReader reader, IReadOnlyDictionary<string, int> columns)
{
    public string? this[string column] =>
        columns.TryGetValue(column, out var index) && !reader.IsDBNull(index)
        && Convert.ToString(reader.GetValue(index), CultureInfo.InvariantCulture) is { Length: > 0 } text ? text : null;
}

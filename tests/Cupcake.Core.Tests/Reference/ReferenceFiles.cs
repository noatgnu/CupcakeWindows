using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Cupcake.Core.Tests.Reference;

public sealed class ReferenceFiles
{
    public const string Address = "https://releases.example.org/latest";
    private readonly Uri address;
    public const string Phospho = """
        [{"id": "record_id", "description": "21"}, {"id": "delta_mono_mass", "description": "79.966331"}, {"id": "delta_avge_mass", "description": "79.9799"},
         {"id": "delta_composition", "description": "H O(3) P"},
         {"id": "spec_1_hidden", "description": "0,0"}, {"id": "spec_1_site", "description": "T,S"}, {"id": "spec_1_position", "description": "Anywhere,Anywhere"},
         {"id": "spec_1_classification", "description": "Post-translational,Post-translational"},
         {"id": "spec_2_hidden", "description": "0"}, {"id": "spec_2_site", "description": "Y"}, {"id": "spec_2_position", "description": "Anywhere"},
         {"id": "spec_2_classification", "description": "Post-translational"},
         {"id": "spec_3_hidden", "description": "1"}, {"id": "spec_3_site", "description": "D"}, {"id": "spec_3_misc_notes", "description": "Rare"}]
        """;

    private static readonly Lazy<IReadOnlyList<Release>> Built = new(() => [.. Build()]);
    private readonly Dictionary<string, byte[]> served;

    public ReferenceFiles(string address = Address)
    {
        this.address = new Uri(address);
        served = Built.Value.ToDictionary(release => FileOf(release.Name), release => release.Content);
    }

    public List<string> Requests { get; } = [];

    public HttpClient Client => new(new StubHandler((request, _) => Respond(request)));

    public void Replace(string name, byte[] content) => served[FileOf(name)] = content;

    public void Remove(string name) => served.Remove(FileOf(name));

    public byte[] Packed(string name) => served[FileOf(name)];

    public HttpResponseMessage Respond(HttpRequestMessage request)
    {
        var name = request.RequestUri!.Segments[^1];
        lock (Requests)
        {
            Requests.Add($"{name} {request.Headers.UserAgent} {request.Headers.Authorization?.ToString() ?? "none"}");
        }

        return name switch
        {
            "latest" => StubHandler.Json(JsonSerializer.Serialize(new
            {
                assets = served.Keys.Prepend("manifest-v1.json")
                    .Select(file => new { name = file, browser_download_url = new Uri(address, $"files/{file}") }),
            })),
            "manifest-v1.json" => StubHandler.Json(JsonSerializer.Serialize(new
            {
                format_version = 1,
                tables = Built.Value.Select(release => new
                {
                    dataset = "ontology", name = release.Name, file = FileOf(release.Name), row_count = release.Rows,
                    uncompressed_bytes = release.Length, compressed_bytes = release.Content.Length,
                }),
            })),
            _ when served.TryGetValue(name, out var content) => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(content) },
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        };
    }

    private static IEnumerable<Release> Build()
    {
        yield return Pack("species", "species", ["code", "taxon", "official_name", "common_name", "synonym"],
            ["MOUSE", 10090, "Mus musculus", "Mouse", null], ["HUMAN", 9606, "Homo sapiens", "Human", null], ["XANCP", 190485, "Xanthomonas campestris", null, null]);
        yield return Pack("ncbi_taxonomy", "ncbi_taxonomy", ["tax_id", "scientific_name", "common_name", "synonyms", "rank", "parent_tax_id"],
            [10090, "Mus musculus", "house mouse", "", "species", 862507], [9606, "Homo sapiens", "human", "", "species", 9605], [63221, "Homo sapiens neanderthalensis", null, "", "subspecies", 9606]);
        yield return Pack("unimod", "unimod", ["accession", "name", "definition", "additional_data"], ["UNIMOD:21", "Phospho", "Phosphorylation.", Phospho]);
        yield return Pack("ms_unique_vocabularies", "ms_unique_vocabularies", ["accession", "name", "definition", "term_type"],
            ["MS:1000449", "LTQ Orbitrap", "Finnigan Orbitrap MS.", "instrument"], ["MS:9999999", "Orbitrap attribute", null, "sample attribute"], ["MS:1001251", "Trypsin", "Enzyme trypsin.", "cleavage agent"]);
        yield return Pack("uberon", "uberon", ["identifier", "name", "definition", "synonyms", "parent_terms"], ["UBERON:0002107", "liver", "An exocrine gland.", "iecur", "UBERON:0002365"]);
        yield return Pack("bto", "bto", ["identifier", "name", "definition", "synonyms", "parent_terms"], ["BTO:0000759", "liver", null, null, null]);
        yield return Pack("chebi", "chebi", ["identifier", "name", "definition", "synonyms", "formula", "mass", "charge", "inchi", "smiles"],
            ["CHEBI:15377", "water", "An oxygen hydride.", "H2O", "H2O", 18.01, 0, "InChI=1S/H2O/h1H2", "[H]O[H]"]);
        yield return Pack("system", "column_template",
            ["id", "name", "column_name", "column_type", "default_value", "ontology_type", "ontology_options", "custom_ontology_filters", "possible_default_values", "input_type", "units", "source_schema"],
            [7, "organism", "characteristics[organism]", "characteristics", null, "species", """["species"]""", "{}", "[]", "text", "[]", "base"],
            [8, "instrument", "comment[instrument]", "comment", null, "ms_unique_vocabularies", """["ms_unique_vocabularies"]""",
                """{"ms_unique_vocabularies": {"term_type": "sample attribute"}}""", "[]", "text", "[]", "ms-proteomics"]);
        yield return Pack("sdrf", "schema", ["name", "display_name", "usable_alone", "columns_json"], ["base", "base", 0, "[]"]);
        yield return Pack("protocols_io_unit", "protocols_io_unit", ["id", "name"]);
    }

    private static string FileOf(string name) => $"{name}.sqlite.gz";

    private static Release Pack(string name, string table, string[] columns, params object?[][] rows)
    {
        var file = Path.GetTempFileName();
        try
        {
            using (var connection = new SqliteConnection($"Data Source={file};Pooling=False"))
            {
                connection.Open();
                using var transaction = connection.BeginTransaction();
                using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = $"CREATE TABLE \"{table}\" ({string.Join(", ", columns.Select(column => $"\"{column}\""))})";
                command.ExecuteNonQuery();
                foreach (var row in rows)
                {
                    command.CommandText = $"INSERT INTO \"{table}\" VALUES ({string.Join(", ", row.Select((_, index) => $"$v{index}"))})";
                    command.Parameters.Clear();
                    foreach (var (index, value) in row.Index())
                    {
                        command.Parameters.AddWithValue($"$v{index}", value ?? DBNull.Value);
                    }

                    command.ExecuteNonQuery();
                }

                transaction.Commit();
            }

            var plain = File.ReadAllBytes(file);
            using var packed = new MemoryStream();
            using (var gzip = new GZipStream(packed, CompressionLevel.Fastest))
            {
                gzip.Write(plain);
            }

            return new Release(name, packed.ToArray(), rows.Length, plain.Length);
        }
        finally
        {
            File.Delete(file);
        }
    }

    private sealed record Release(string Name, byte[] Content, int Rows, int Length);
}

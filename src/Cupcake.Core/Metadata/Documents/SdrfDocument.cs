using System.Globalization;
using System.Text.Json.Serialization;
using Cupcake.Core.Browsing.Text;

namespace Cupcake.Core.Metadata.Documents;

public sealed record SdrfDocument
{
    public const int MostSamples = 500;
    private const string SourceName = "source name";
    private const string AssayName = "assay name";

    public Guid Id { get; init; } = Guid.NewGuid();

    public required string Name { get; init; }

    public string? TemplateName { get; init; }

    public required int SampleCount { get; init; }

    public required IReadOnlyList<SdrfColumn> Columns { get; init; }

    public long LastColumnId { get; init; }

    public SdrfAttachment? Attachment { get; init; }

    public int Version { get; init; } = 1;

    public string? ExternalFile { get; init; }

    public bool IsExternalFileBehind { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset UpdatedAt { get; init; }

    [JsonIgnore]
    public string FileName
    {
        get
        {
            var name = Name.Trim() is { Length: > 0 } typed ? typed : "metadata";
            return name.EndsWith(".tsv", StringComparison.OrdinalIgnoreCase) ? name : $"{name}.sdrf.tsv";
        }
    }

    [JsonIgnore]
    public int EmptyRequiredCells => MetadataSummary.EmptyRequiredCells(Columns.Select(column => column.AsMetadataColumn()), SampleCount);

    internal static SdrfDocument Blank(string name, int sampleCount) => Create(name, null, sampleCount,
    [
        new SdrfColumn { Id = 1, Name = SourceName, Type = "special", Mandatory = true },
        new SdrfColumn
        {
            Id = 2, Name = "characteristics[organism]", Type = "characteristics", Mandatory = true, OntologyType = "ncbitaxon", OntologyOptions = ["ncbitaxon"],
        },
        new SdrfColumn { Id = 3, Name = AssayName, Type = "special", Mandatory = true },
        new SdrfColumn { Id = 4, Name = "comment[data file]", Type = "comment", Mandatory = true },
    ]);

    internal static SdrfDocument From(SdrfTemplate template, string name, int sampleCount) =>
        Create(name, template.Name, sampleCount, [.. template.Columns.Select((column, index) => SdrfColumn.From(column, index + 1))]);

    internal SdrfDocument WithSampleCount(int count) => count <= SampleCount ? this with { SampleCount = count } : this with
    {
        SampleCount = count,
        Columns =
        [
            .. Columns.Select(column => column.Name.Equals(SourceName, StringComparison.OrdinalIgnoreCase) ? WithAddedNames(column, "sample", count)
                : column.Name.Equals(AssayName, StringComparison.OrdinalIgnoreCase) ? WithAddedNames(column, "run", count)
                : column),
        ],
    };

    internal SdrfDocument WithNewColumn(string name, string type, string ontology, bool isRequired) => this with
    {
        LastColumnId = LastColumnId + 1,
        Columns =
        [
            .. Columns,
            new SdrfColumn
            {
                Id = LastColumnId + 1, Name = name, DisplayName = SdrfColumn.DisplayNameOf(name), Type = type, Mandatory = isRequired,
                OntologyType = ontology.Length > 0 ? ontology : null, OntologyOptions = ontology.Length > 0 ? [ontology] : [],
            },
        ],
    };

    private SdrfColumn WithAddedNames(SdrfColumn column, string prefix, int count)
    {
        var names = column.ValuesFor(SampleCount).ToList();
        var used = names.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var number = SampleCount;
        while (names.Count < count)
        {
            string name;
            do
            {
                number++;
                name = string.Create(CultureInfo.InvariantCulture, $"{prefix} {number}");
            }
            while (used.Contains(name));

            names.Add(name);
        }

        return column.WithValues(names);
    }

    private static SdrfDocument Create(string name, string? template, int sampleCount, IReadOnlyList<SdrfColumn> columns)
    {
        var count = Math.Max(1, sampleCount);
        return new SdrfDocument
        {
            Name = name,
            TemplateName = template,
            SampleCount = count,
            LastColumnId = columns.Count,
            Columns =
            [
                .. columns.Select(column => column with { DisplayName = column.DisplayName ?? SdrfColumn.DisplayNameOf(column.Name) })
                    .Select(column => column.Name.Equals(SourceName, StringComparison.OrdinalIgnoreCase) ? Numbered(column, "sample")
                        : column.Name.Equals(AssayName, StringComparison.OrdinalIgnoreCase) ? Numbered(column, "run")
                        : column),
            ],
        };

        SdrfColumn Numbered(SdrfColumn column, string noun) =>
            column.WithValues([.. Enumerable.Range(1, count).Select(sample => $"{noun} {sample}")]);
    }
}

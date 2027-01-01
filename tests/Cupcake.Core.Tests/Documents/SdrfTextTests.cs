using Cupcake.Core.Metadata.Documents;
using Cupcake.Core.Sync;
using Xunit;

namespace Cupcake.Core.Tests.Documents;

public sealed class SdrfTextTests
{
    private const string Tool = "cupcake-windows v1.4.0";
    private const string ToolHeader = "comment[sdrf annotation tool]";
    private static readonly string Published = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "PXD019185_PXD018883.sdrf.tsv"));

    [Fact]
    public void APublishedFileKeepsEveryCell()
    {
        var document = SdrfText.Read(Published, "published");
        var again = SdrfText.Read(SdrfText.Write(document), "published");

        Assert.True(document.Columns.Count >= 25);
        Assert.True(document.SampleCount >= 10);
        Assert.True(document.Columns.Count(column => column.Name == "comment[modification parameters]") >= 2);
        Assert.Equal(CellsOf(document), CellsOf(again));
        Assert.Equal(Published.ReplaceLineEndings("\n").TrimEnd('\n'), SdrfText.Write(document).TrimEnd('\n'));
    }

    [Fact]
    public void QuotesMarksAndSpecialValuesSurvive()
    {
        var document = SdrfText.Read(
            "\uFEFFsource name\tcharacteristics[organism]\tcomment[note]\tcharacteristics[age]\r\n"
            + "s1\tHomo sapiens\t\"line1\twith\ttab\"\tnot applicable\r\n\t\t\t\r\n"
            + "s2\tHomo sapiens\t\"quoted \"\"value\"\"\"\tNot Applicable\r\n",
            "Quoted");

        Assert.Equal((2, 4), (document.SampleCount, document.Columns.Count));
        Assert.Equal(("Homo sapiens", 0), (document.Columns[1].Value, document.Columns[1].Modifiers.Count));
        Assert.Equal(["line1\twith\ttab", "quoted \"value\""], document.Columns[2].ValuesFor(2));
        Assert.False(document.Columns[3].NotApplicable);
        Assert.True(document.Columns[3].WithValues(["not applicable", "not applicable"]).NotApplicable);
        Assert.Equal(CellsOf(document), CellsOf(SdrfText.Read(SdrfText.Write(document), "Quoted")));
        Assert.Empty(SdrfText.Read("", "Nothing").Columns);
    }

    [Fact]
    public void ExportingNamesTheToolOnce()
    {
        var published = SdrfText.Read(Published, "published");
        var named = SdrfText.Read(SdrfText.Write(published, Tool), "named");
        Assert.Equal(published.Columns.Count, named.Columns.Count);
        Assert.Equal([Tool], Assert.Single(named.Columns, column => column.Name == ToolHeader).ValuesFor(named.SampleCount).Distinct());
        Assert.DoesNotContain(named.Columns, column => column.Name == "comment[tool metadata]");

        var both = SdrfText.Read("source name\tcomment[tool metadata]\tcomment[sdrf annotation tool]\ns1\tlesSDRF v0.1.0\tmanual curation\n", "both");
        Assert.Equal($"source name\t{ToolHeader}\ns1\t{Tool}\n", SdrfText.Write(both, Tool));

        var factors = SdrfText.Read("source name\tcomment[data file]\tfactor value[disease]\ns1\ta.raw\tnormal\ns2\tb.raw\tcancer\n", "factors");
        Assert.Equal(
            $"source name\tcomment[data file]\t{ToolHeader}\tfactor value[disease]\ns1\ta.raw\t{Tool}\tnormal\ns2\tb.raw\t{Tool}\tcancer\n",
            SdrfText.Write(factors, Tool));
        Assert.Matches(@"^[\w-]+ v[\d.]+[\w.-]*$", AnnotationTool.Current);
    }

    [Theory]
    [InlineData("ms-proteomics", "ms-proteomics")]
    [InlineData("Human MS Proteomics", "ms-proteomics-human")]
    [InlineData("NT=ms-proteomics;VV=v1.1.0", "ms-proteomics")]
    [InlineData("ms-proteomics, human v1.1.0", "ms-proteomics-human")]
    [InlineData("ms-proteomics, human 1.1.0", "ms-proteomics-human")]
    [InlineData("ms-proteomics,vertebrates", "ms-proteomics-vertebrates")]
    [InlineData("something else", "ms-proteomics")]
    [InlineData(" ", null)]
    public void TheTemplateNamedInAFileIsFound(string hint, string? expected) => Assert.Equal(expected, SdrfTemplates.Matching(hint)?.Id);

    [Fact]
    public void AFileTakesItsRulesFromTheTemplateItNames()
    {
        var document = SdrfText.Read(
            "source name\tCharacteristics[organism]\tcomment[mine]\tcomment[sdrf template]\ns1\t\tx\tNT=ms-proteomics;VV=v1.1.0\n", "file");

        Assert.Equal("MS Proteomics (Default)", document.TemplateName);
        var organism = document.Columns[1];
        Assert.Equal(("Characteristics[organism]", "organism", true, "ncbitaxon"), (organism.Name, organism.DisplayName, organism.Mandatory, organism.OntologyType));
        Assert.Contains("homo sapiens", organism.PossibleDefaultValues);
        Assert.Equal(("mine", "comment", false), (document.Columns[2].DisplayName, document.Columns[2].Type, document.Columns[2].Mandatory));
        Assert.Equal(1, document.EmptyRequiredCells);
    }

    [Fact]
    public void DifferencesAreFoundForEachOfTwoColumnsWithTheSameName()
    {
        const string uploaded = "source name\tcomment[modification parameters]\tcomment[modification parameters]\ns1\ta\tb\ns2\ta\tb\n";
        var document = SdrfText.Read(uploaded, "file");
        Assert.Empty(SdrfDifferences.Between(uploaded, document)!);

        var changed = document with { Columns = [document.Columns[0], document.Columns[1], document.Columns[2].WithValues(["b", "c"])] };
        var difference = Assert.Single(SdrfDifferences.Between(uploaded, changed)!);
        Assert.Equal(("comment[modification parameters]", 2), (difference.ColumnName, difference.Occurrence));
        Assert.Equal([new SampleValue(2, "c")], difference.Samples);

        Assert.Null(SdrfDifferences.Between(uploaded, document with { SampleCount = 3 }));
        Assert.Null(SdrfDifferences.Between(uploaded, document with { Columns = [document.Columns[0]] }));
    }

    private static IEnumerable<string> CellsOf(SdrfDocument document) =>
        document.Columns.Select(column => $"{column.Name}: {string.Join('|', column.ValuesFor(document.SampleCount))}");
}

using Cupcake.Core.Metadata;
using Cupcake.Core.Notebooks.Entities;
using Xunit;

namespace Cupcake.Core.Tests.Editing;

public sealed class MetadataRuleTests
{
    [Theory]
    [InlineData("[{\"type\": \"values\", \"params\": {\"values\": [\"male\", \"female\"]}}]", "Male", null)]
    [InlineData("[{\"type\": \"values\", \"params\": {\"values\": [\"male\", \"female\"]}}]", "none", "Must be one of: male, female")]
    [InlineData("[{\"type\": \"values\", \"params\": {\"values\": [\"male\"]}}]", "Not Applicable", null)]
    [InlineData("[{\"type\": \"values\", \"params\": {\"values\": [\"male\"], \"special_values\": [\"mixed\"]}}]", "mixed", null)]
    [InlineData("[{\"type\": \"number_with_unit\", \"params\": {\"units\": [\"ppm\", \"Da\"]}}]", "10 ppm", null)]
    [InlineData("[{\"type\": \"number_with_unit\", \"params\": {\"units\": [\"ppm\", \"Da\"]}}]", "10", "Expected a unit (ppm, Da)")]
    [InlineData("[{\"type\": \"number_with_unit\", \"params\": {\"units\": [\"ppm\", \"Da\"]}}]", "10 kg", "Unit must be one of: ppm, Da")]
    [InlineData("[{\"type\": \"number_with_unit\"}]", "ten", "Expected a numeric value")]
    [InlineData("[{\"type\": \"pattern\", \"params\": {\"pattern\": \"^\\\\d+$\"}}]", "x", "Does not match required pattern")]
    [InlineData("[{\"type\": \"pattern\", \"params\": {\"pattern\": \"([\"}}]", "x", null)]
    [InlineData("[{\"type\": \"semver\", \"params\": {\"prefix\": \"v\"}}]", "v1.1.0", null)]
    [InlineData("[{\"type\": \"semver\"}]", "1.1", "Expected semantic version (e.g. 1.0.0)")]
    [InlineData("[{\"type\": \"accession\", \"params\": {\"format\": \"biosample\"}}]", "SAMEA123", null)]
    [InlineData("[{\"type\": \"accession\", \"params\": {\"format\": \"cellosaurus\"}}]", "HeLa", "Expected accession format")]
    [InlineData("[{\"type\": \"ontology\"}]", "AC=MS:1001251", "Missing ontology term name (NT=...)")]
    [InlineData("[{\"type\": \"ontology\"}]", "NT=Trypsin;AC=MS:1001251", null)]
    [InlineData("not json", "anything", null)]
    public void ValuesAreCheckedLikeOnTheServer(string validators, string value, string? expected)
    {
        var column = Column();
        column.ValidatorsJson = validators;
        Assert.Equal(expected, ColumnRules.Of(column).ProblemWith(value));
    }

    [Fact]
    public void TheFirstRangeThatNamesASampleGivesItsValue()
    {
        var column = Column();
        column.Value = "human";
        column.Modifiers = [new("2-3", "mouse"), new("3,5", "rat")];
        Assert.Equal(["human", "mouse", "mouse", "human", "rat"], ColumnValues.BySample(column, 5));
        Assert.Equal(["human: samples 1, 4", "mouse: samples 2 to 3", "rat: sample 5"],
            ColumnValues.Groups(column, 5).Select(group => $"{group.Value}: {ColumnValues.Describe(group.Samples)}"));
        Assert.Equal([1, 4], ColumnValues.SamplesWithoutOwnValue(column, 5));
    }

    [Fact]
    public void TheDefaultFallsBackToTheColumnsFlags()
    {
        var column = Column();
        ColumnValues.SetDefault(column, "Not Applicable");
        Assert.True(column.NotApplicable);
        column.Value = null;
        Assert.Equal("not applicable", ColumnValues.DefaultOf(column));
        ColumnValues.SetDefault(column, "");
        Assert.Equal("", ColumnValues.DefaultOf(column));
    }

    [Fact]
    public void StructuredValuesAreReadAndWritten()
    {
        var keys = SdrfSyntax.KeysFor("comment[modification parameters]", "comment")!;
        var parsed = SdrfSyntax.Parse("NT=Oxidation; AC=UNIMOD:35;MT=Variable;XX=1", keys);
        Assert.Equal("NT=Oxidation;AC=UNIMOD:35;MT=Variable", SdrfSyntax.Format(keys, key => parsed.GetValueOrDefault(key) ?? ""));
        Assert.Equal((30, 6, 0), SdrfSyntax.ParseAge("30Y6M0D"));
        Assert.Null(SdrfSyntax.ParseAge("30"));
        Assert.Null(SdrfSyntax.KeysFor("characteristics[organism]", "characteristics"));
    }

    private static CachedMetadataColumn Column() =>
        new() { ServerId = 5, MetadataTableServerId = 2, Name = "characteristics[sex]", Type = "characteristics" };
}

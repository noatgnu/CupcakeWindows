using System.Text;
using Cupcake.Core.Metadata;
using Cupcake.Core.Reference;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Xunit;

namespace Cupcake.Core.Tests.Reference;

public sealed class ReferenceStoreTests : IDisposable
{
    private static readonly OntologySource Species = new("species");
    private readonly ReferenceHarness harness = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose() => harness.Dispose();

    [Fact]
    public void TheMigrationsMatchTheEntities()
    {
        using var context = new ReferenceContextFactory().CreateDbContext([]);
        Assert.False(context.Database.HasPendingModelChanges());
        Assert.Equal(4, context.Model.GetEntityTypes().Count());
    }

    [Fact]
    public async Task EveryKnownTableOfTheReleaseIsImported()
    {
        var shown = new List<string>();
        harness.Loader.Changed += () => shown.Add(harness.Loader.Progress is { } now ? $"{now.Finished}/{now.Total} {now.Table?.Name} {now.Stage}" : "done");
        Assert.Empty(await harness.Loader.RunAsync());
        var imports = await harness.Store.ImportsAsync(Cancellation);
        Assert.Equal(9, imports.Count);
        Assert.DoesNotContain("protocols_io_unit", imports.Keys);
        Assert.All(imports.Values, time => Assert.Equal(ReferenceHarness.Now, time));
        Assert.Equal("0/0  Downloading", shown[0]);
        Assert.Contains("0/9 species Downloading", shown);
        Assert.Contains("0/9 species Importing", shown);
        Assert.Contains("8/9 sdrf Importing", shown);
        Assert.Equal("done", shown[^1]);
        Assert.Empty(Directory.GetFiles(harness.Paths.StagingDirectory));
        Assert.All(harness.Files.Requests, request => Assert.EndsWith(" Cupcake none", request, StringComparison.Ordinal));
        Assert.Equal(["Homo sapiens"], await TitlesAsync(harness.Open(), Species, "human"));
    }

    [Fact]
    public async Task ImportingAgainReplacesTheTable()
    {
        await harness.LoadAsync("species", "uberon");
        await harness.LoadAsync("species");
        Assert.Equal(["Homo sapiens"], await TitlesAsync(harness.Store, Species, "sapiens"));
        Assert.Equal(["liver"], await TitlesAsync(harness.Store, new("uberon"), "liver"));
    }

    [Fact]
    public async Task ADamagedDownloadKeepsWhatWasImportedAndTheRestGoOn()
    {
        await harness.LoadAsync("species");
        var whole = harness.Files.Packed("species");
        harness.Files.Replace("species", whole[..(whole.Length / 2)]);
        harness.Files.Replace("bto", Encoding.UTF8.GetBytes("not packed"));
        var failed = await harness.Loader.RunAsync();
        Assert.Equal(["Species: The download was damaged. Try again.", "BRENDA Tissue Ontology: The download was damaged. Try again."], failed);
        Assert.Equal(["Homo sapiens"], await TitlesAsync(harness.Store, Species, "sapiens"));
        Assert.Equal(8, (await harness.Store.ImportsAsync(Cancellation)).Count);
        Assert.Empty(Directory.GetFiles(harness.Paths.StagingDirectory));
    }

    [Fact]
    public async Task AnIncompleteReleaseIsReported()
    {
        harness.Files.Remove("species");
        Assert.Equal(
            "The latest reference data release is incomplete. Try again later.",
            (await Assert.ThrowsAsync<SyncException>(() => harness.Loader.RunAsync())).Message);
        Assert.Null(harness.Loader.Progress);
    }

    [Fact]
    public async Task NoConnectionIsReported()
    {
        var release = new ReferenceRelease(new HttpClient(new StubHandler((_, _) => throw new HttpRequestException("offline"))), new Uri(ReferenceFiles.Address));
        Assert.StartsWith(
            "The reference data can't be downloaded right now.",
            (await Assert.ThrowsAsync<SyncException>(() => release.TablesAsync(Cancellation))).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARunCanBeCancelled()
    {
        harness.Loader.Changed += () =>
        {
            if (harness.Loader.Progress?.Table?.Name == "unimod")
            {
                harness.Loader.Cancel();
            }
        };
        Assert.Empty(await harness.Loader.RunAsync());
        Assert.Equal(["ncbi_taxonomy", "species"], (await harness.Store.ImportsAsync(Cancellation)).Keys.Order());
        Assert.Null(harness.Loader.Progress);
    }

    [Fact]
    public async Task ADamagedDatabaseIsStartedAgain()
    {
        await harness.LoadAsync("species");
        harness.Store.Close();
        File.Delete($"{harness.Paths.ReferenceDatabaseFile}-wal");
        await File.WriteAllTextAsync(harness.Paths.ReferenceDatabaseFile, new string('x', 5000), Cancellation);
        var again = harness.Open();
        Assert.Empty(await again.ImportsAsync(Cancellation));
        again.Close();
    }

    [Fact]
    public async Task NothingIsMadeOnTheDiskUntilDataIsImported()
    {
        Assert.Empty(await harness.Store.ImportsAsync(Cancellation));
        Assert.Empty(await harness.Store.SearchAsync(Species, "homo", OntologyMatch.Contains, cancellationToken: Cancellation));
        Assert.False(File.Exists(harness.Paths.ReferenceDatabaseFile));
    }

    [Fact]
    public async Task SearchesLookInTheFieldsOfEachDatabase()
    {
        await harness.LoadAsync("species", "ncbi_taxonomy", "ms_unique_vocabularies", "uberon", "chebi");
        Assert.Empty(await TitlesAsync(harness.Store, Species, "H"));
        Assert.Equal(["Xanthomonas campestris"], await TitlesAsync(harness.Store, Species, "THOMO"));
        Assert.Empty(await TitlesAsync(harness.Store, Species, "thomo", OntologyMatch.StartsWith));
        Assert.Equal(["Homo sapiens"], await TitlesAsync(harness.Store, Species, "human", OntologyMatch.StartsWith));
        Assert.Equal(["Homo sapiens", "Homo sapiens neanderthalensis"], await TitlesAsync(harness.Store, new("ncbi_taxonomy"), "homo"));
        Assert.Equal(["Homo sapiens"], await TitlesAsync(harness.Store, new("ncbi_taxonomy"), "9606"));
        Assert.Equal(["LTQ Orbitrap", "Orbitrap attribute"], await TitlesAsync(harness.Store, new("ms_unique_vocabularies"), "orbitrap"));
        Assert.Equal(["LTQ Orbitrap"], await TitlesAsync(harness.Store, new("ms_unique_vocabularies", "instrument"), "orbitrap"));
        Assert.Equal(["liver"], await TitlesAsync(harness.Store, new("uberon"), "iecur"));
        Assert.Empty(await TitlesAsync(harness.Store, new("uberon"), "exocrine"));
        Assert.Equal(["water"], await TitlesAsync(harness.Store, new("chebi"), "h2o"));
    }

    [Fact]
    public void ModificationDetailsAreRead()
    {
        var parsed = UnimodDetails.Read(ReferenceFiles.Phospho);
        Assert.Equal(("79.966331", "79.9799", "H O(3) P"), (parsed.MonoMass, parsed.AverageMass, parsed.Composition));
        Assert.Equal(["1", "2", "3"], parsed.Specifications.Keys.Order());
        Assert.Equal("T,S", parsed.Specifications["1"]["site"]);
        Assert.Equal("Rare", parsed.Specifications["3"]["misc_notes"]);
        Assert.Equal(2, parsed.Shown.Count());
        Assert.Empty(UnimodDetails.Read(null).Specifications);
        Assert.Empty(UnimodDetails.Read("not json").Specifications);
    }

    [Theory]
    [InlineData("ncbitaxon", "characteristics[organism]", "species, ncbi_taxonomy")]
    [InlineData("cl", "characteristics[cell type]", "cell_ontology")]
    [InlineData("mondo", "characteristics[disease]", "human_disease, mondo")]
    [InlineData("ms", "comment[instrument]", "ms_unique_vocabularies:instrument")]
    [InlineData("ms", "comment[ms2 mass analyzer]", "ms_unique_vocabularies:mass analyzer type")]
    [InlineData("ms", "comment[other]", "ms_unique_vocabularies")]
    [InlineData("efo", "characteristics[developmental stage]", "ms_unique_vocabularies:developmental stage")]
    [InlineData("psi-ms", "comment[instrument]", "psi_ms")]
    [InlineData("PRIDE", "comment[label]", "ms_unique_vocabularies:sample attribute")]
    [InlineData("species", "characteristics[organism]", "species")]
    [InlineData("ncit", "characteristics[disease]", "")]
    public void OntologyNamesFollowTheServer(string name, string column, string expected) => Assert.Equal(
        expected, string.Join(", ", OntologyNames.For(name, column).Select(source => source.Kind is { } kind ? $"{source.Database}:{kind}" : source.Database)));

    [Theory]
    [InlineData(73, "73 bytes")]
    [InlineData(81401, "81 KB")]
    [InlineData(85291730, "85.3 MB")]
    public void SizesAreShortened(long bytes, string expected) => Assert.Equal(expected, FileSizes.Text(bytes));

    private static async Task<IEnumerable<string>> TitlesAsync(
        ReferenceStore store, OntologySource source, string text, OntologyMatch match = OntologyMatch.Contains) =>
        (await store.SearchAsync(source, text, match, cancellationToken: Cancellation)).Select(term => term.Title);
}

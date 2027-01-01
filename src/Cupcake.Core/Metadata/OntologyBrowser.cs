using System.Globalization;
using System.Text.Json;
using Cupcake.Core.Browsing;
using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Reference;
using Cupcake.Core.Storage;
using Cupcake.Core.Sync;

namespace Cupcake.Core.Metadata;

public sealed record OntologyDatabase(string Key, string Name, bool IsAvailable, bool IsChosen);

public sealed record OntologyGroup(string Database, IReadOnlyList<OntologyTerm> Terms)
{
    public string Title => string.Create(CultureInfo.CurrentCulture, $"{ReferenceTables.NameOf(Database)} ({Terms.Count})");
}

public sealed class OntologyBrowser(ReferenceStore store, ViewPreferences preferences, BrowseSource? source)
{
    public bool CanSearchOnline => source?.Sync is not null;

    public async Task<IReadOnlyList<OntologyDatabase>> DatabasesAsync(bool isOnline, CancellationToken cancellationToken = default)
    {
        var imported = isOnline ? null : await store.ImportsAsync(cancellationToken).ConfigureAwait(false);
        var chosen = isOnline ? preferences.OnlineOntologies : preferences.OfflineOntologies;
        return
        [
            .. ReferenceTables.Terms.Select(table =>
            {
                var isAvailable = imported?.ContainsKey(table.Key) ?? true;
                return new OntologyDatabase(table.Key, table.Name, isAvailable, chosen?.Contains(table.Key) ?? isAvailable);
            }),
        ];
    }

    public void Choose(bool isOnline, IEnumerable<string> databases)
    {
        if (isOnline)
        {
            preferences.OnlineOntologies = [.. databases];
        }
        else
        {
            preferences.OfflineOntologies = [.. databases];
        }
    }

    public async Task<IReadOnlyList<OntologyGroup>> SearchAsync(
        string text, bool isOnline, OntologyMatch match, CancellationToken cancellationToken = default)
    {
        var search = text.Trim();
        if (search.Length < OntologySearch.MinimumLength)
        {
            return [];
        }

        var databases = (await DatabasesAsync(isOnline, cancellationToken).ConfigureAwait(false))
            .Where(database => database is { IsAvailable: true, IsChosen: true })
            .Select(database => database.Key)
            .ToList();
        var groups = isOnline
            ? await SearchServerAsync(databases, search, match, cancellationToken).ConfigureAwait(false)
            : await SearchStoreAsync(databases, search, match, cancellationToken).ConfigureAwait(false);
        return [.. groups.Where(group => group.Terms.Count > 0).OrderBy(group => group.Title, StringComparer.CurrentCultureIgnoreCase)];
    }

    private async Task<IReadOnlyList<OntologyGroup>> SearchStoreAsync(
        List<string> databases, string search, OntologyMatch match, CancellationToken cancellationToken)
    {
        var groups = new List<OntologyGroup>();
        foreach (var database in databases)
        {
            groups.Add(new OntologyGroup(
                database, await store.SearchAsync(new OntologySource(database), search, match, cancellationToken: cancellationToken).ConfigureAwait(false)));
        }

        return groups;
    }

    private async Task<IReadOnlyList<OntologyGroup>> SearchServerAsync(
        List<string> databases, string search, OntologyMatch match, CancellationToken cancellationToken)
    {
        IReadOnlyList<OntologyGroup> groups = [];
        await source!.OnServerAsync(
            async (connection, _, running) =>
            {
                ApiException? failure = null;
                groups = await Task.WhenAll(databases.Select(async database =>
                {
                    try
                    {
                        var found = await connection.Client.GetAsync<OntologySuggestionsResponse>(
                            "ontology/search/suggest/",
                            [
                                new("q", search), new("type", database),
                                new("limit", OntologySearch.ShownPerDatabase.ToString(CultureInfo.InvariantCulture)),
                                new("match", OntologySearch.NameOf(match)),
                            ],
                            cancellationToken: running).ConfigureAwait(false);
                        return new OntologyGroup(database, [.. found.Suggestions.Select(term => TermOf(term, database))]);
                    }
                    catch (ApiException exception)
                    {
                        failure = exception;
                        return new OntologyGroup(database, []);
                    }
                })).ConfigureAwait(false);
                if (failure is not null && groups.All(group => group.Terms.Count == 0))
                {
                    throw failure;
                }
            },
            cancellationToken).ConfigureAwait(false);
        return groups;
    }

    private static OntologyTerm TermOf(OntologySuggestionDto term, string database)
    {
        switch (database)
        {
            case ReferenceTables.Unimod when term.FullData is { } data:
                return new OntologyTerm
                {
                    Database = database, Title = data.Name ?? term.DisplayName, Accession = data.Accession ?? term.Value,
                    Definition = data.Definition ?? term.Description, Details = UnimodDetails.Write(data),
                };
            case ReferenceTables.Taxonomy:
                var taxon = term.TaxonomyFullData;
                return new OntologyTerm
                {
                    Database = database, Title = taxon?.ScientificName ?? term.DisplayName, CommonName = taxon?.CommonName ?? term.Description,
                    Synonyms = taxon?.Synonyms, Kind = taxon?.Rank,
                };
            case ReferenceTables.Species:
                var species = term.SpeciesFullData;
                return new OntologyTerm
                {
                    Database = database, Title = species?.OfficialName ?? term.DisplayName, CommonName = species?.CommonName ?? term.Description,
                    Synonyms = species?.Synonym,
                };
            case ReferenceTables.Compounds when term.ChebiFullData is { } compound:
                return new OntologyTerm
                {
                    Database = database, Title = compound.Name ?? term.DisplayName, Accession = compound.Identifier ?? term.Value,
                    Definition = compound.Definition ?? term.Description, Synonyms = compound.Synonyms,
                    Details = ReferenceTables.Pairs(
                        ("Formula", compound.Formula), ("Mass", compound.Mass?.ToString(CultureInfo.InvariantCulture)),
                        ("Charge", compound.Charge?.ToString(CultureInfo.InvariantCulture)), ("InChI", compound.Inchi), ("SMILES", compound.Smiles)),
                };
            case ReferenceTables.SubcellularLocation when term.SubcellularLocationFullData is { } location:
                return new OntologyTerm
                {
                    Database = database, Title = location.LocationIdentifier ?? term.DisplayName, Accession = location.Accession ?? term.Value,
                    Definition = location.Definition ?? term.Description, Synonyms = location.Synonyms,
                    Details = ReferenceTables.Pairs(("Topology", location.TopologyIdentifier), ("Orientation", location.OrientationIdentifier)),
                };
            default:
                return new OntologyTerm { Database = database, Title = term.DisplayName, Accession = term.Value, Definition = term.Description };
        }
    }
}

public static class OntologyTermText
{
    private static readonly (string Title, string[] Labels)[] Sections =
    [
        ("Properties", ["Formula", "Mass", "Charge"]), ("Structure", ["InChI", "SMILES"]), ("Topology", ["Topology", "Orientation"]),
        ("Cross-References", ["Gene Ontology", "Links"]), ("Annotation", ["Annotation"]), ("References", ["References"]),
    ];

    public static string BadgeOf(OntologyTerm term) =>
        term.Database == ReferenceTables.Unimod ? UnimodDetails.Read(term.Details).MonoMass is { } mass ? $"\u0394{mass}" : "" : term.Kind ?? "";

    public static string SummaryOf(OntologyTerm term) => string.Join('\n', new[]
    {
        term.CommonName, term.Definition, string.IsNullOrEmpty(term.Synonyms) ? null : $"Synonyms: {term.Synonyms}",
        term.Database == ReferenceTables.Compounds ? PairsOf(term).GetValueOrDefault("Formula") : term.Accession,
    }.Where(line => !string.IsNullOrEmpty(line)).Select(line => line!.ReplaceLineEndings(" ")));

    public static IReadOnlyList<DetailSection> Describe(OntologyTerm term)
    {
        var isUnimod = term.Database == ReferenceTables.Unimod;
        var isTaxonomy = term.Database is ReferenceTables.Taxonomy || (term.Database is ReferenceTables.Species && term.Accession is null);
        var unimod = isUnimod ? UnimodDetails.Read(term.Details) : UnimodDetails.Empty;
        var pairs = isUnimod ? [] : PairsOf(term);
        DetailSection[] sections =
        [
            Fields(
                "Overview",
                (isTaxonomy ? "Scientific Name" : "Name", term.Title), ("Common Name", term.CommonName), ("Accession", term.Accession),
                (isTaxonomy ? "Rank" : "Type", term.Kind), ("Parent Taxon ID", pairs.GetValueOrDefault("Parent Taxon ID"))),
            Fields("Definition", ("", term.Definition)),
            Fields("Mass", ("Delta Mono Mass", unimod.MonoMass), ("Delta Avge Mass", unimod.AverageMass), ("Composition", unimod.Composition)),
            new DetailSection("Specifications", [.. unimod.Shown.Select(SpecificationOf)]),
            .. Sections.Select(section => Fields(section.Title, [.. section.Labels.Select(label =>
                (section.Labels.Length == 1 ? "" : label, pairs.GetValueOrDefault(label)))])),
            Fields("Synonyms", ("", term.Synonyms)),
            Fields("Related Terms", ("", term.RelatedTerms)),
        ];
        return [.. sections.Where(section => section.Items.Count > 0)];
    }

    private static EntryItem SpecificationOf(IReadOnlyDictionary<string, string> specification) => new(
        $"Site: {specification.GetValueOrDefault("site")}", $"Position: {specification.GetValueOrDefault("position")}")
    {
        Text = $"Class: {specification.GetValueOrDefault("classification")}",
    };

    private static DetailSection Fields(string title, params (string Label, string? Value)[] fields) => new(
        title, [.. fields.Where(field => !string.IsNullOrEmpty(field.Value)).Select(field => new FieldItem(field.Label, field.Value!))]);

    private static Dictionary<string, string> PairsOf(OntologyTerm term)
    {
        try
        {
            return string.IsNullOrEmpty(term.Details) ? [] : JsonSerializer.Deserialize<Dictionary<string, string>>(term.Details) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}

using System.Text.Json;
using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;

namespace Cupcake.Core.Metadata;

internal static class OntologyTerms
{
    public const int MinimumSearch = 2;
    private const string Limit = "10";
    private const string MassSpectrometry = "ms_unique_vocabularies";

    public static bool AppliesTo(CachedMetadataColumn column) => !string.IsNullOrEmpty(column.OntologyType) || DefaultFor(column.Name) is not null;

    public static async Task<IReadOnlyList<OntologySuggestionDto>> SearchAsync(
        SyncConnection connection, CachedMetadataColumn column, string search, CancellationToken cancellationToken)
    {
        if (search.Length < MinimumSearch)
        {
            return [];
        }

        if (!string.IsNullOrEmpty(column.OntologyType) && column.ServerId > 0)
        {
            var found = await connection.Client.GetAsync<OntologySuggestionsResponse>(
                "metadata-columns/ontology_suggestions/",
                [
                    new("column_id", column.ServerId.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                    new("search", search), new("limit", Limit), new("search_type", "icontains"),
                ],
                cancellationToken: cancellationToken).ConfigureAwait(false);
            if (found.Suggestions.Count > 0)
            {
                return found.Suggestions;
            }
        }

        if (DefaultFor(column.Name) is not { } fallback)
        {
            return [];
        }

        List<KeyValuePair<string, string>> query = [new("q", search), new("type", fallback.Type), new("limit", Limit), new("match", "contains")];
        if (fallback.TermType is { } term)
        {
            query.Add(new("custom_filters", JsonSerializer.Serialize(
                new Dictionary<string, Dictionary<string, string>> { [fallback.Type] = new() { ["term_type"] = term } })));
        }

        return (await connection.Client.GetAsync<OntologySuggestionsResponse>(
            "ontology/search/suggest/", query, cancellationToken: cancellationToken).ConfigureAwait(false)).Suggestions;
    }

    public static IEnumerable<SuggestedText> OptionsFor(OntologySuggestionDto term, bool isModification) =>
        isModification ? ModificationOptions(term) : [new SuggestedText(ValueOf(term), term.DisplayName, DetailOf(term))];

    internal static (string Type, string? TermType)? DefaultFor(string columnName) => columnName.Trim().ToLowerInvariant() switch
    {
        "characteristics[organism]" => ("species", null),
        "characteristics[disease]" => ("human_disease", null),
        "characteristics[organism part]" => ("tissue", null),
        "characteristics[cell type]" => ("cell_ontology", null),
        "comment[modification parameters]" => ("unimod", null),
        "comment[instrument]" => (MassSpectrometry, "instrument"),
        "comment[ms2 analyzer type]" => (MassSpectrometry, "mass analyzer type"),
        "comment[cleavage agent details]" => (MassSpectrometry, "cleavage agent"),
        "characteristics[ancestry category]" => (MassSpectrometry, "ancestral category"),
        "characteristics[sex]" => (MassSpectrometry, "sex"),
        "characteristics[developmental stage]" => (MassSpectrometry, "developmental stage"),
        "comment[label]" => (MassSpectrometry, "sample attribute"),
        _ => null,
    };

    private static string ValueOf(OntologySuggestionDto term)
    {
        var name = term.FullData?.Name?.Trim() ?? "";
        var accession = term.FullData?.Accession?.Trim() ?? "";
        return name.Length == 0 ? term.DisplayName : accession.Length == 0 ? name : $"NT={name};AC={accession}";
    }

    private static string DetailOf(OntologySuggestionDto term) => string.Join(
        " · ", new[] { term.FullData?.Accession, term.Description == term.DisplayName ? null : term.Description }.Where(text => !string.IsNullOrEmpty(text)));

    private static IEnumerable<SuggestedText> ModificationOptions(OntologySuggestionDto term)
    {
        var data = term.FullData;
        RowList<FormOption> known =
        [
            .. new[] { (SdrfSyntax.Accession, data?.Accession), (SdrfSyntax.Formula, data?.DeltaComposition), (SdrfSyntax.Mass, data?.DeltaMonoMass) }
                .Where(field => !string.IsNullOrEmpty(field.Item2))
                .Select(field => new FormOption(field.Item1, field.Item2!)),
        ];
        var name = string.IsNullOrEmpty(data?.Name) ? term.DisplayName : data.Name;
        yield return new SuggestedText(name, term.DisplayName, DetailOf(term)) { Fills = known };
        foreach (var (_, specification) in (data?.Specifications ?? new Dictionary<string, IReadOnlyDictionary<string, string>>())
            .Where(entry => entry.Value.GetValueOrDefault("hidden") != "1")
            .OrderBy(entry => entry.Key, StringComparer.Ordinal))
        {
            var site = specification.GetValueOrDefault("site") ?? "";
            var position = specification.GetValueOrDefault("position") ?? "";
            var classification = specification.GetValueOrDefault("classification") ?? "";
            yield return new SuggestedText(
                name,
                term.DisplayName,
                string.Join(" · ", new[] { site.Length > 0 ? $"Site {site}" : "", position, classification }.Where(text => text.Length > 0)))
            {
                Fills =
                [
                    .. known,
                    .. site.Length > 0 ? [new FormOption(SdrfSyntax.Target, site)] : Array.Empty<FormOption>(),
                    .. position.Length > 0
                        ? [new FormOption(SdrfSyntax.Position, SdrfSyntax.Positions.Contains(position) ? position : SdrfSyntax.Positions[0])]
                        : Array.Empty<FormOption>(),
                    .. ModificationTypeOf(classification) is { } type
                        ? [new FormOption(SdrfSyntax.ModificationType, type)]
                        : Array.Empty<FormOption>(),
                ],
            };
        }
    }

    private static string? ModificationTypeOf(string classification) => classification switch
    {
        "Chemical derivatization" or "Pre-translational" => "Fixed",
        "Post-translational" or "Artefact" or "Multiple" or "Other" => "Variable",
        _ => null,
    };
}

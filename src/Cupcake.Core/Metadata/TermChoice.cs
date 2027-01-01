using System.Text.Json;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Reference;

namespace Cupcake.Core.Metadata;

internal sealed record TermChoice(string Label, string? Name, string? Accession, string? Definition)
{
    private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> None =
        new Dictionary<string, IReadOnlyDictionary<string, string>>();

    public string? Composition { get; init; }

    public string? Mass { get; init; }

    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Specifications { get; init; } = None;

    public static TermChoice Of(OntologySuggestionDto term) => new(term.DisplayName, term.FullData?.Name, term.FullData?.Accession, term.Description)
    {
        Composition = term.FullData?.DeltaComposition, Mass = term.FullData?.DeltaMonoMass,
        Specifications = term.FullData?.Specifications ?? None,
    };

    public static TermChoice Of(OntologyTerm term)
    {
        if (term.Database is ReferenceTables.Species or ReferenceTables.Taxonomy)
        {
            return new TermChoice(term.Title, null, null, term.CommonName);
        }

        var known = term.Database == ReferenceTables.Unimod ? UnimodDetails.Read(term.Details) : UnimodDetails.Empty;
        return new TermChoice(term.Title, term.Title, term.Accession, term.Definition)
        {
            Composition = known.Composition, Mass = known.MonoMass, Specifications = known.Specifications,
        };
    }
}

public sealed record UnimodDetails(
    string? MonoMass, string? AverageMass, string? Composition, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Specifications)
{
    private const string SpecificationPrefix = "spec_";
    private const string Hidden = "hidden";

    public static UnimodDetails Empty { get; } = new(null, null, null, new Dictionary<string, IReadOnlyDictionary<string, string>>());

    public IEnumerable<IReadOnlyDictionary<string, string>> Shown => ShownIn(Specifications);

    public static IEnumerable<IReadOnlyDictionary<string, string>> ShownIn(
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> specifications) => specifications
        .Where(entry => entry.Value.GetValueOrDefault(Hidden) != "1")
        .OrderBy(entry => entry.Key, StringComparer.Ordinal)
        .Select(entry => entry.Value);

    public static UnimodDetails Read(string? json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return Empty;
        }

        try
        {
            var fields = (JsonSerializer.Deserialize<List<Entry>>(json, JsonSerializerOptions.Web) ?? [])
                .Where(entry => entry.Id is not null && entry.Description is not null)
                .GroupBy(entry => entry.Id!)
                .ToDictionary(group => group.Key, group => group.Last().Description!);
            return new UnimodDetails(
                fields.GetValueOrDefault("delta_mono_mass"), fields.GetValueOrDefault("delta_avge_mass"), fields.GetValueOrDefault("delta_composition"),
                fields
                    .Where(field => field.Key.StartsWith(SpecificationPrefix, StringComparison.Ordinal))
                    .Select(field => (Parts: field.Key[SpecificationPrefix.Length..].Split('_', 2), field.Value))
                    .Where(field => field.Parts.Length == 2)
                    .GroupBy(field => field.Parts[0])
                    .ToDictionary(
                        group => group.Key,
                        group => (IReadOnlyDictionary<string, string>)group.ToDictionary(field => field.Parts[1], field => field.Value)));
        }
        catch (JsonException)
        {
            return Empty;
        }
    }

    public static string Write(UnimodFullData term)
    {
        var fields = new[] { ("delta_mono_mass", term.DeltaMonoMass), ("delta_composition", term.DeltaComposition) }
            .Where(field => field.Item2 is not null)
            .Select(field => new Entry(field.Item1, field.Item2))
            .Concat(term.Specifications.SelectMany(
                specification => specification.Value.Select(field => new Entry($"{SpecificationPrefix}{specification.Key}_{field.Key}", field.Value))));
        return JsonSerializer.Serialize(fields, JsonSerializerOptions.Web);
    }

    private sealed record Entry(string? Id, string? Description);
}

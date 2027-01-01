using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text.Json.Serialization;

namespace Cupcake.Core.Metadata.Documents;

public sealed record SdrfTemplateColumn
{
    public required string Name { get; init; }

    public string? DisplayName { get; init; }

    public required string Type { get; init; }

    public bool Mandatory { get; init; }

    public string? OntologyType { get; init; }

    public IReadOnlyList<string>? OntologyOptions { get; init; }

    public IReadOnlyList<string>? PossibleDefaultValues { get; init; }

    [JsonPropertyName("validatorsJSON")]
    public string? ValidatorsJson { get; init; }

    public string? InputType { get; init; }

    public string? Units { get; init; }

    public string? DefaultValue { get; init; }
}

public sealed record SdrfTemplate(
    string Id, string Name, IReadOnlyList<string> SchemaNames, string Description, IReadOnlyList<SdrfTemplateColumn> Columns);

public static class SdrfTemplates
{
    private const string Resource = "Cupcake.Core.SdrfTemplates.json";
    private const string Usual = "ms-proteomics";
    private const int ExactMatch = 100;
    private const int SharedSchema = 10;
    private static readonly Lazy<IReadOnlyList<SdrfTemplate>> Loaded = new(Load);

    public static IReadOnlyList<SdrfTemplate> All => Loaded.Value;

    public static SdrfTemplate? Matching(string? hint)
    {
        if (string.IsNullOrWhiteSpace(hint))
        {
            return null;
        }

        var name = hint.Trim();
        if (All.FirstOrDefault(template => Is(template.Id, name) || Is(template.Name, name)) is { } exact)
        {
            return exact;
        }

        var schemas = name.Replace("nt=", "", StringComparison.OrdinalIgnoreCase)
            .Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries)
            .Where(part => !IsVersion(part))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return All
            .Select(template => (Template: template, Shared: template.SchemaNames.Count(schemas.Contains)))
            .Where(match => match.Shared > 0)
            .OrderByDescending(match => (match.Template.SchemaNames.Count == match.Shared && schemas.Count == match.Shared ? ExactMatch : 0)
                + (match.Shared * SharedSchema)
                - Math.Abs(match.Template.SchemaNames.Count - schemas.Count))
            .Select(match => match.Template)
            .FirstOrDefault()
            ?? All.FirstOrDefault(template => template.Id == Usual);
    }

    private static bool Is(string known, string name) => known.Equals(name, StringComparison.OrdinalIgnoreCase);

    private static bool IsVersion(string part) => part.StartsWith("vv=", StringComparison.OrdinalIgnoreCase)
        || Regex.IsMatch(part, @"^v?[0-9]+(\.[0-9]+)*\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static IReadOnlyList<SdrfTemplate> Load()
    {
        using var stream = typeof(SdrfTemplates).Assembly.GetManifestResourceStream(Resource)!;
        return JsonSerializer.Deserialize<Bundle>(stream, JsonSerializerOptions.Web)!.Templates;
    }

    private sealed record Bundle(int Version, IReadOnlyList<SdrfTemplate> Templates);
}

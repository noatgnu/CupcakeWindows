using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.RegularExpressions;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Reference;

namespace Cupcake.Core.Metadata;

public sealed partial class ColumnRules
{
    private const string Ontology = "ontology";
    private const string NumberWithUnit = "number_with_unit";
    private const string Semver = "semver";
    private const string Accession = "accession";
    private const int ListedValues = 5;
    private static readonly TimeSpan PatternTimeout = TimeSpan.FromMilliseconds(250);
    private static readonly string[] SpecialValues = [ColumnValues.NotApplicable, ColumnValues.NotAvailable, "anonymized", "pooled"];
    private static readonly ConcurrentDictionary<string, Regex?> Patterns = new();
    private readonly string? inputType;
    private readonly bool hasOntology;
    private readonly bool isNumberWithUnit;
    private readonly bool isVersion;
    private readonly bool isAccession;
    private readonly IReadOnlyList<string> units;
    private readonly IReadOnlyList<string> special;
    private readonly string? pattern;
    private readonly string? accessionPattern;
    private readonly string versionPattern;

    private ColumnRules(CachedMetadataColumn column, OfflineColumnTemplate? template)
    {
        var validators = ValidatorsOf(column.ValidatorsJson);
        var custom = ObjectOf(column.CustomValidationRulesJson);
        inputType = column.InputType ?? template?.InputType;
        var options = column.OntologyOptions.Count > 0 ? column.OntologyOptions : ListOf(template?.OntologyOptions);
        var defaults = column.PossibleDefaultValues.Count > 0 ? column.PossibleDefaultValues : ListOf(template?.PossibleDefaultValues);
        OntologyType = string.IsNullOrEmpty(column.OntologyType) ? template?.OntologyType ?? "" : column.OntologyType;
        Ontologies =
        [
            .. options.Prepend(OntologyType)
                .Concat(validators.Where(validator => validator.Type == Ontology).SelectMany(validator => TextsOf(validator.Parameters, "ontologies")))
                .Where(name => name.Length > 0)
                .Distinct(),
        ];
        OntologyFilters = template?.OntologyFilters;
        TermSources = [.. Ontologies.Select(name => OntologyNames.For(name, column.Name, OntologyFilters))];
        TermScope = string.Join('/', Ontologies) + string.Concat(TermSources.SelectMany(sources => sources).Select(source => $"|{source.Database}:{source.Kind}"));
        hasOntology = OntologyType.Length > 0
            || options.Count > 0
            || Is(Ontology);
        isNumberWithUnit = Is(NumberWithUnit);
        isVersion = Is(Semver);
        isAccession = Is(Accession);
        AllowedValues = First(validators, "values", "values") is { Count: > 0 } values ? values
            : inputType == "select" ? defaults
            : [];
        units = First(validators, NumberWithUnit, "units") is { Count: > 0 } listed ? listed
            : column.Units.Count > 0 ? column.Units
            : ListOf(template?.Units);
        special = [.. TextsOf(custom, "special_values"), .. validators.SelectMany(validator => TextsOf(validator.Parameters, "special_values"))];
        pattern = FirstText(validators, "pattern", "pattern") ?? TextOf(custom, "pattern");
        accessionPattern = AccessionPattern(
            FirstText(validators, Accession, "format") ?? TextOf(custom, "accession_format"), FirstText(validators, Accession, "prefix"));
        var prefix = FirstText(validators, Semver, "prefix") is { } text ? $"(?:{Regex.Escape(text)})?" : "";
        versionPattern = $@"^{prefix}\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?$";

        bool Is(string type) => inputType == type || validators.Any(validator => validator.Type == type);
    }

    public IReadOnlyList<string> AllowedValues { get; }

    internal string OntologyType { get; }

    internal IReadOnlyList<string> Ontologies { get; }

    internal IReadOnlyList<IReadOnlyList<OntologySource>> TermSources { get; }

    internal string TermScope { get; }

    internal string? OntologyFilters { get; }

    internal bool HasOntology => hasOntology;

    public static ColumnRules Of(CachedMetadataColumn column) => new(column, null);

    internal static ColumnRules Of(CachedMetadataColumn column, OfflineColumnTemplate? template) => new(column, template);

    public string? ProblemWith(string value) => ProblemWith(value, null);

    internal string? ProblemWith(string value, TermVerdicts? verdicts)
    {
        var text = value.Trim();
        if (text.Length == 0 || Contains(SpecialValues, text) || Contains(special, text))
        {
            return null;
        }

        if (AllowedValues.Count > 0 && !Contains(AllowedValues, text))
        {
            return $"Must be one of: {string.Join(", ", AllowedValues.Take(ListedValues))}";
        }

        return (isNumberWithUnit ? UnitProblem(text) : null)
            ?? (pattern is not null && Matches(text, pattern) == false ? "Does not match required pattern" : null)
            ?? (isVersion && Matches(text, versionPattern) == false ? "Expected semantic version (e.g. 1.0.0)" : null)
            ?? (isAccession && accessionPattern is not null && Matches(text, accessionPattern) == false ? "Expected accession format" : null)
            ?? (hasOntology ? TermProblem(text) ?? verdicts?.ProblemWith(this, text) : null);
    }

    internal static bool IsStructured(string text) => text.Contains("NT=", StringComparison.Ordinal) || text.Contains("AC=", StringComparison.Ordinal);

    private static string? TermProblem(string text) =>
        IsStructured(text)
        && !text.Split(';', StringSplitOptions.TrimEntries).Any(pair => pair.StartsWith("NT=", StringComparison.Ordinal) && pair.Length > 3)
            ? "Missing ontology term name (NT=...)"
            : null;

    private static string? AccessionPattern(string? format, string? prefix) => format switch
    {
        null => prefix is null ? null : $@"^(?:{prefix})\d+$",
        _ when format.Equals("biosample", StringComparison.OrdinalIgnoreCase) => @"^SAM[NED][A-Z]?\d+$",
        _ when format.Equals("cellosaurus", StringComparison.OrdinalIgnoreCase) => "^CVCL_[A-Z0-9]{4}$",
        _ when format.StartsWith('^') || format.EndsWith('$') => format,
        _ => null,
    };

    private static bool? Matches(string text, string pattern)
    {
        var regex = Patterns.GetOrAdd(pattern, Compile);
        try
        {
            return regex?.IsMatch(text);
        }
        catch (RegexMatchTimeoutException)
        {
            return null;
        }
    }

    private static Regex? Compile(string pattern)
    {
        try
        {
            return new Regex(pattern, RegexOptions.CultureInvariant, PatternTimeout);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static bool Contains(IEnumerable<string> values, string text) => values.Contains(text, StringComparer.OrdinalIgnoreCase);

    private static IReadOnlyList<string>? First(IEnumerable<Validator> validators, string type, string key) => validators
        .Where(validator => validator.Type == type)
        .Select(validator => TextsOf(validator.Parameters, key))
        .FirstOrDefault(texts => texts.Count > 0);

    private static string? FirstText(IEnumerable<Validator> validators, string type, string key) => validators
        .Where(validator => validator.Type == type)
        .Select(validator => TextOf(validator.Parameters, key))
        .FirstOrDefault(text => text is not null);

    private static string? TextOf(JsonElement parent, string key) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(key, out var found) && found.ValueKind == JsonValueKind.String
        && found.GetString() is { Length: > 0 } text ? text : null;

    private static List<string> TextsOf(JsonElement parent, string key) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(key, out var found) && found.ValueKind == JsonValueKind.Array
            ? [.. found.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString()!)]
            : [];

    private static List<string> ListOf(string? json) => ObjectOf(json) is { ValueKind: JsonValueKind.Array } list
        ? [.. list.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString()!)]
        : [];

    private static List<Validator> ValidatorsOf(string? json)
    {
        var root = ObjectOf(json);
        return root.ValueKind != JsonValueKind.Array
            ? []
            : [.. root.EnumerateArray()
                .Where(item => TextOf(item, "type") is not null)
                .Select(item => new Validator(TextOf(item, "type")!, item.TryGetProperty("params", out var parameters) ? parameters : default))];
    }

    private static JsonElement ObjectOf(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return default;
        }

        try
        {
            return JsonSerializer.Deserialize<JsonElement>(json);
        }
        catch (JsonException)
        {
            return default;
        }
    }

    [GeneratedRegex(@"^-?[0-9]+(?:\.[0-9]+)?\s*([A-Za-z%/µμ°][A-Za-z0-9%/µμ°._-]*)?$", RegexOptions.CultureInvariant)]
    private static partial Regex Quantity();

    private string? UnitProblem(string text)
    {
        var match = Quantity().Match(text);
        return !match.Success ? "Expected a numeric value"
            : units.Count == 0 ? null
            : !match.Groups[1].Success ? $"Expected a unit ({string.Join(", ", units)})"
            : Contains(units, match.Groups[1].Value) ? null
            : $"Unit must be one of: {string.Join(", ", units)}";
    }

    private sealed record Validator(string Type, JsonElement Parameters);
}

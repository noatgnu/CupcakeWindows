using System.Text.Json.Serialization;
using Cupcake.Core.Networking.Json;

namespace Cupcake.Core.Networking.Dtos;

public sealed record JobAutocompleteFields
{
    [DefaultIfNull]
    public IReadOnlyList<string> Funders { get; init; } = [];

    [DefaultIfNull]
    public IReadOnlyList<string> CostCenters { get; init; } = [];

    [DefaultIfNull]
    public IReadOnlyDictionary<string, IReadOnlyList<string>> SearchEngines { get; init; } =
        new Dictionary<string, IReadOnlyList<string>>();

    [JsonIgnore]
    public IReadOnlyList<string> SearchEngineNames =>
        [.. SearchEngines.Keys.Order(StringComparer.CurrentCultureIgnoreCase)];

    public IReadOnlyList<string> Versions(string searchEngine) =>
        SearchEngines.FirstOrDefault(pair => string.Equals(pair.Key, searchEngine.Trim(), StringComparison.OrdinalIgnoreCase)).Value ?? [];
}

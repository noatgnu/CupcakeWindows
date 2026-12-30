using System.Text.Json;
using System.Text.Json.Serialization;
using Cupcake.Core.Networking.Json;

namespace Cupcake.Core.Networking.Dtos;

public sealed record OntologySuggestionDto
{
    public required string Id { get; init; }

    public required string Value { get; init; }

    public required string DisplayName { get; init; }

    public string? Description { get; init; }

    public required string OntologyType { get; init; }

    [JsonPropertyName("full_data")]
    public JsonElement? RawFullData { get; init; }

    [JsonIgnore]
    public UnimodFullData? FullData => ReadFullData<UnimodFullData>();

    [JsonIgnore]
    public TaxonomyFullData? TaxonomyFullData => ReadFullData<TaxonomyFullData>();

    [JsonIgnore]
    public SpeciesFullData? SpeciesFullData => ReadFullData<SpeciesFullData>();

    [JsonIgnore]
    public ChebiFullData? ChebiFullData => ReadFullData<ChebiFullData>();

    [JsonIgnore]
    public SubcellularLocationFullData? SubcellularLocationFullData => ReadFullData<SubcellularLocationFullData>();

    private T? ReadFullData<T>()
        where T : class
    {
        try
        {
            return RawFullData?.Deserialize<T>(ApiJson.Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

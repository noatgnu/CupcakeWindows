using Cupcake.Core.Notebooks.Entities;

namespace Cupcake.Core.Metadata.Documents;

public sealed record SdrfColumn
{
    public required long Id { get; init; }

    public required string Name { get; init; }

    public string? DisplayName { get; init; }

    public required string Type { get; init; }

    public string? Value { get; init; }

    public bool NotApplicable { get; init; }

    public bool NotAvailable { get; init; }

    public bool Mandatory { get; init; }

    public string? OntologyType { get; init; }

    public IReadOnlyList<string> OntologyOptions { get; init; } = [];

    public IReadOnlyList<string> PossibleDefaultValues { get; init; } = [];

    public string? ValidatorsJson { get; init; }

    public string? InputType { get; init; }

    public IReadOnlyList<string> Units { get; init; } = [];

    public IReadOnlyList<MetadataColumnModifier> Modifiers { get; init; } = [];

    public IReadOnlyList<string> ValuesFor(int sampleCount) => ColumnValues.BySample(AsMetadataColumn(), sampleCount);

    public SdrfColumn WithValues(IReadOnlyList<string> values)
    {
        var usual = values.GroupBy(value => value).MaxBy(group => group.Count())?.Key ?? "";
        var isUniform = values.All(value => value == usual);
        var notApplicable = isUniform && usual.Equals(ColumnValues.NotApplicable, StringComparison.OrdinalIgnoreCase);
        var notAvailable = isUniform && usual.Equals(ColumnValues.NotAvailable, StringComparison.OrdinalIgnoreCase);
        return this with
        {
            Value = notApplicable || notAvailable || usual.Length == 0 ? null : usual,
            NotApplicable = notApplicable,
            NotAvailable = notAvailable,
            Modifiers = ColumnValues.ModifiersFor(
                values.Select((value, index) => (value, Sample: index + 1)).Where(entry => entry.value != usual).ToDictionary(entry => entry.Sample, entry => entry.value)),
        };
    }

    public CachedMetadataColumn AsMetadataColumn(int position = 0) => new()
    {
        ServerId = Id, MetadataTableServerId = 0, Name = Name, DisplayName = DisplayName, Type = Type, ColumnPosition = position,
        Value = Value, NotApplicable = NotApplicable, NotAvailable = NotAvailable, Mandatory = Mandatory,
        OntologyType = OntologyType, OntologyOptions = [.. OntologyOptions], PossibleDefaultValues = [.. PossibleDefaultValues],
        ValidatorsJson = ValidatorsJson, InputType = InputType, Units = [.. Units], Modifiers = [.. Modifiers],
    };

    internal static SdrfColumn From(SdrfTemplateColumn template, long id) => new()
    {
        Id = id, Name = template.Name, DisplayName = template.DisplayName ?? DisplayNameOf(template.Name), Type = template.Type,
        Value = template.DefaultValue, Mandatory = template.Mandatory, OntologyType = template.OntologyType,
        OntologyOptions = template.OntologyOptions ?? [], PossibleDefaultValues = template.PossibleDefaultValues ?? [],
        ValidatorsJson = template.ValidatorsJson, InputType = template.InputType,
        Units = (template.Units ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries),
    };

    internal static string TypeOf(string header) =>
        new[] { "characteristics", "comment", "factor value" }
            .FirstOrDefault(type => header.Trim().StartsWith($"{type}[", StringComparison.OrdinalIgnoreCase)) ?? "special";

    internal static string DisplayNameOf(string header)
    {
        var name = header.Trim();
        var open = name.IndexOf('[', StringComparison.Ordinal);
        return open >= 0 && name.EndsWith(']') && name[(open + 1)..^1] is { Length: > 0 } inner ? inner : name;
    }
}

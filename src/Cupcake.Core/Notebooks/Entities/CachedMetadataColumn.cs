namespace Cupcake.Core.Notebooks.Entities;

public sealed class CachedMetadataColumn : IServerKeyed
{
    public required long ServerId { get; set; }

    public required long MetadataTableServerId { get; set; }

    public required string Name { get; set; }

    public string? DisplayName { get; set; }

    public string Title => string.IsNullOrEmpty(DisplayName) ? Name : DisplayName;

    public required string Type { get; set; }

    public long? TemplateServerId { get; set; }

    public int ColumnPosition { get; set; }

    public string? Value { get; set; }

    public bool NotApplicable { get; set; }

    public bool NotAvailable { get; set; }

    public bool Mandatory { get; set; }

    public bool Hidden { get; set; }

    public bool Readonly { get; set; }

    public string? OntologyType { get; set; }

    public List<string> OntologyOptions { get; set; } = [];

    public List<string> PossibleDefaultValues { get; set; } = [];

    public string? ValidatorsJson { get; set; }

    public string? InputType { get; set; }

    public List<string> Units { get; set; } = [];

    public string? CustomValidationRulesJson { get; set; }

    public bool StaffOnly { get; set; }

    public List<MetadataColumnModifier> Modifiers { get; set; } = [];

    public string? UpdatedAt { get; set; }
}

namespace Cupcake.Core.Notebooks.Entities;

public sealed class CachedMetadataTableTemplate : IServerKeyed
{
    public required long ServerId { get; set; }

    public required string Name { get; set; }

    public string? TemplateDescription { get; set; }

    public string? OwnerUsername { get; set; }

    public string Visibility { get; set; } = "private";

    public bool IsDefault { get; set; }

    public int ColumnCount { get; set; }

    public long? LabGroupServerId { get; set; }

    public bool CanEdit { get; set; }

    public bool CanDelete { get; set; }

    public List<string> SchemaNames { get; set; } = [];

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

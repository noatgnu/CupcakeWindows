namespace Cupcake.Core.Notebooks.Entities;

public sealed class CachedColumnTemplateSchema
{
    public required long TemplateServerId { get; set; }

    public required string SchemaName { get; set; }
}

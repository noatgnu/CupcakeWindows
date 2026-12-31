namespace Cupcake.Core.Notebooks.Entities;

public sealed class CompletedItem
{
    public required Guid SessionClientId { get; set; }

    public required Guid ItemClientId { get; set; }
}

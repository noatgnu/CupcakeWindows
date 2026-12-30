namespace Cupcake.Core.Notebooks.Entities;

public sealed class CachedProtocolRating
{
    public required long ProtocolServerId { get; set; }

    public required long ServerId { get; set; }

    public required int ComplexityRating { get; set; }

    public required int DurationRating { get; set; }
}

namespace Cupcake.Core.Notebooks.Entities;

public sealed class CachedInstrumentJobAnnotation : IServerKeyed
{
    public required long ServerId { get; set; }

    public required Guid InstrumentJobClientId { get; set; }

    public string? AnnotationText { get; set; }

    public string? AnnotationType { get; set; }

    public string Role { get; set; } = "user";

    public int Order { get; set; }

    public long? InstrumentUsageServerId { get; set; }
}

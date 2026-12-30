namespace Cupcake.Core.Notebooks.Entities;

public sealed class CachedProtocolStep : IServerLinked
{
    public Guid ClientId { get; set; } = Guid.NewGuid();

    public long? ServerId { get; set; }

    public required string StepDescription { get; set; }

    public required int Order { get; set; }

    public int? StepDuration { get; set; }

    public Guid? SectionClientId { get; set; }

    public CachedProtocolSection? Section { get; set; }
}

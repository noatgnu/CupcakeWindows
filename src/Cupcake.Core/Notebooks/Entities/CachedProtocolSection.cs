namespace Cupcake.Core.Notebooks.Entities;

public sealed class CachedProtocolSection : IServerLinked
{
    public Guid ClientId { get; set; } = Guid.NewGuid();

    public long? ServerId { get; set; }

    public string? SectionDescription { get; set; }

    public required int Order { get; set; }

    public int? SectionDuration { get; set; }

    public Guid? ProtocolClientId { get; set; }

    public CachedProtocol? Protocol { get; set; }

    public List<CachedProtocolStep> Steps { get; set; } = [];
}

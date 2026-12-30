namespace Cupcake.Core.Notebooks.Entities;

public sealed class CachedInstrumentJob : IServerLinked
{
    public Guid ClientId { get; set; } = Guid.NewGuid();

    public long? ServerId { get; set; }

    public string? JobName { get; set; }

    public string JobType { get; set; } = "analysis";

    public string Status { get; set; } = "draft";

    public Guid? ProjectClientId { get; set; }

    public long? InstrumentServerId { get; set; }

    public string? SubmittedAt { get; set; }

    public string? CompletedAt { get; set; }

    public long? MetadataTableServerId { get; set; }

    public long? LabGroupServerId { get; set; }

    public List<long> StaffServerIds { get; set; } = [];

    public List<string> StaffUsernames { get; set; } = [];

    public bool CanEditStaffOnlyColumns { get; set; }

    public string? Funder { get; set; }

    public string? CostCenter { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public long? OwnerServerId { get; set; }

    public string? OwnerUsername { get; set; }
}

namespace Cupcake.Core.Notebooks.Entities;

public sealed class CachedMaintenanceLog : IServerKeyed
{
    public required long ServerId { get; set; }

    public required long InstrumentServerId { get; set; }

    public required string InstrumentName { get; set; }

    public string? MaintenanceDate { get; set; }

    public string MaintenanceType { get; set; } = "routine";

    public string Status { get; set; } = "pending";

    public string? MaintenanceDescription { get; set; }

    public string? MaintenanceNotes { get; set; }

    public bool IsTemplate { get; set; }
}

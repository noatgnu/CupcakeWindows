namespace Cupcake.Core.Networking.Dtos;

public sealed record MaintenanceLogDto
{
    public required long Id { get; init; }

    public required long Instrument { get; init; }

    public string? InstrumentName { get; init; }

    public string? MaintenanceDate { get; init; }

    public required string MaintenanceType { get; init; }

    public required string Status { get; init; }

    public string? MaintenanceDescription { get; init; }

    public string? MaintenanceNotes { get; init; }

    public required bool IsTemplate { get; init; }
}

public sealed record CreateMaintenanceLogRequest
{
    public required long Instrument { get; init; }

    public string? MaintenanceDate { get; init; }

    public required string MaintenanceType { get; init; }

    public required string Status { get; init; }

    public string? MaintenanceDescription { get; init; }

    public string? MaintenanceNotes { get; init; }
}

public sealed record UpdateMaintenanceLogStatusRequest
{
    public required string Status { get; init; }
}

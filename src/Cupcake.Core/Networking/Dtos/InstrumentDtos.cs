using Cupcake.Core.Networking.Json;

namespace Cupcake.Core.Networking.Dtos;

public sealed record InstrumentDto
{
    public required long Id { get; init; }

    public required string InstrumentName { get; init; }

    public string? InstrumentDescription { get; init; }

    public required bool Enabled { get; init; }

    public required bool AcceptsBookings { get; init; }

    public required bool AllowOverlappingBookings { get; init; }

    public required bool MaintenanceOverdue { get; init; }

    public long? MetadataTableId { get; init; }

    public string? MetadataTableName { get; init; }

    public long? User { get; init; }

    [DefaultIfNull]
    public bool IsVaulted { get; init; } = false;

    public string? CreatedAt { get; init; }

    public string? UpdatedAt { get; init; }
}

public sealed record CreateInstrumentRequest
{
    public required string InstrumentName { get; init; }

    public string? InstrumentDescription { get; init; }

    public required bool Enabled { get; init; }

    public required bool AcceptsBookings { get; init; }

    public required bool AllowOverlappingBookings { get; init; }
}

public sealed record UpdateInstrumentRequest
{
    public required string InstrumentName { get; init; }

    public string? InstrumentDescription { get; init; }

    public required bool Enabled { get; init; }

    public required bool AcceptsBookings { get; init; }

    public required bool AllowOverlappingBookings { get; init; }
}

public sealed record InstrumentUsageDto
{
    public required long Id { get; init; }

    public required long Instrument { get; init; }

    public required string InstrumentName { get; init; }

    public string? TimeStarted { get; init; }

    public string? TimeEnded { get; init; }

    public string? UsageHours { get; init; }

    public required string Description { get; init; }

    public required bool Approved { get; init; }

    public required bool Maintenance { get; init; }

    public long? User { get; init; }

    public string? UserUsername { get; init; }
}

public sealed record CreateInstrumentUsageRequest
{
    public required long Instrument { get; init; }

    public required string TimeStarted { get; init; }

    public string? TimeEnded { get; init; }

    public required string Description { get; init; }

    public required bool Maintenance { get; init; }
}

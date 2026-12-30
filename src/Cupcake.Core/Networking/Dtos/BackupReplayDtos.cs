using System.Text.Json.Serialization;

namespace Cupcake.Core.Networking.Dtos;

public sealed record PublicSiteConfigReplayDto
{
    public string? BackupCrossAccountReplay { get; init; }

    [JsonIgnore]
    public BackupCrossAccountReplayPolicy Policy =>
        BackupCrossAccountReplay == "admin_approval" ? BackupCrossAccountReplayPolicy.AdminApproval : BackupCrossAccountReplayPolicy.Blocked;
}

public sealed record BackupReplayRequestDto
{
    public required long Id { get; init; }

    public required string Status { get; init; }

    public required IReadOnlyList<string> OperationIds { get; init; }

    public required string SourceUsername { get; init; }

    public string DecisionNote { get; init; } = "";

    public string? DecidedByUsername { get; init; }

    public string? ExpiresAt { get; init; }

    [JsonIgnore]
    public BackupReplayRequestStatus ReplayStatus => Status switch
    {
        "approved" => BackupReplayRequestStatus.Approved,
        "denied" => BackupReplayRequestStatus.Denied,
        "expired" => BackupReplayRequestStatus.Expired,
        "used" => BackupReplayRequestStatus.Used,
        _ => BackupReplayRequestStatus.Pending,
    };
}

public sealed record DeletedResourceDto
{
    public required string Type { get; init; }

    public required long Id { get; init; }

    public required string DeletedAt { get; init; }

    public string? DeletedBy { get; init; }

    [JsonIgnore]
    public DateTimeOffset? DeletedDate => ApiDate.Parse(DeletedAt);
}

public sealed record ResourceAvailabilityDto
{
    public required string Type { get; init; }

    public required long Id { get; init; }

    public required string Status { get; init; }

    public required bool CanChange { get; init; }

    public string? DeletedAt { get; init; }

    public string? DeletedBy { get; init; }

    public long? OwnerId { get; init; }

    [JsonIgnore]
    public bool IsAvailable => Status == "available";

    [JsonIgnore]
    public bool IsDeleted => Status == "deleted";

    [JsonIgnore]
    public DateTimeOffset? DeletedDate => ApiDate.Parse(DeletedAt);
}

public sealed record ResourceAvailabilityResponse
{
    public required IReadOnlyList<ResourceAvailabilityDto> Results { get; init; }
}

public sealed record DeletedResourceLookupResponse
{
    public required IReadOnlyList<DeletedResourceDto> Results { get; init; }
}

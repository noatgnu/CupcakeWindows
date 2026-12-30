namespace Cupcake.Core.Networking.Dtos;

public sealed record LabGroupPathSegmentDto
{
    public required long Id { get; init; }

    public required string Name { get; init; }
}

public sealed record LabGroupDto
{
    public required long Id { get; init; }

    public required string Name { get; init; }

    public string? Description { get; init; }

    public long? ParentGroup { get; init; }

    public required IReadOnlyList<LabGroupPathSegmentDto> FullPath { get; init; }

    public long? Creator { get; init; }

    public string? CreatorName { get; init; }

    public required bool IsActive { get; init; }

    public required bool AllowMemberInvites { get; init; }

    public required bool AllowProcessJobs { get; init; }

    public required int MemberCount { get; init; }

    public required int SubGroupsCount { get; init; }

    public required bool IsCreator { get; init; }

    public required bool IsMember { get; init; }

    public required bool CanInvite { get; init; }

    public required bool CanManage { get; init; }

    public required bool CanProcessJobs { get; init; }

    public string? CreatedAt { get; init; }

    public string? UpdatedAt { get; init; }
}

public sealed record CreateLabGroupRequest
{
    public required string Name { get; init; }

    public string? Description { get; init; }

    public long? ParentGroup { get; init; }

    public bool AllowMemberInvites { get; init; } = true;

    public bool AllowProcessJobs { get; init; }
}

public sealed record UpdateLabGroupRequest
{
    public string? Name { get; init; }

    public string? Description { get; init; }

    public bool? AllowMemberInvites { get; init; }

    public bool? AllowProcessJobs { get; init; }
}

public sealed record UserDto
{
    public required long Id { get; init; }

    public required string Username { get; init; }

    public string? FirstName { get; init; }

    public string? LastName { get; init; }
}

public sealed record LabGroupPermissionDto
{
    public required long Id { get; init; }

    public required long User { get; init; }

    public required string UserUsername { get; init; }

    public required long LabGroup { get; init; }

    public required bool CanView { get; init; }

    public required bool CanInvite { get; init; }

    public required bool CanManage { get; init; }

    public required bool CanProcessJobs { get; init; }
}

public sealed record CreateLabGroupPermissionRequest
{
    public required long User { get; init; }

    public required long LabGroup { get; init; }

    public required bool CanView { get; init; }

    public required bool CanInvite { get; init; }

    public required bool CanManage { get; init; }

    public required bool CanProcessJobs { get; init; }
}

public sealed record UpdateLabGroupPermissionRequest
{
    public required bool CanView { get; init; }

    public required bool CanInvite { get; init; }

    public required bool CanManage { get; init; }

    public required bool CanProcessJobs { get; init; }
}

public sealed record LabGroupInvitationDto
{
    public required long Id { get; init; }

    public required long LabGroup { get; init; }

    public required string LabGroupName { get; init; }

    public required long Inviter { get; init; }

    public required string InviterName { get; init; }

    public long? InvitedUser { get; init; }

    public required string InvitedEmail { get; init; }

    public required string Status { get; init; }

    public string? Message { get; init; }

    public string? ExpiresAt { get; init; }

    public string? RespondedAt { get; init; }

    public required bool CanAccept { get; init; }

    public string? CreatedAt { get; init; }

    public string? UpdatedAt { get; init; }
}

public sealed record CreateLabGroupInvitationRequest
{
    public required string InvitedEmail { get; init; }

    public string? Message { get; init; }
}

public sealed record RemoveLabGroupMemberRequest
{
    public required long UserId { get; init; }
}

public sealed record AddLabGroupMemberRequest
{
    public required long UserId { get; init; }
}

public sealed record AddLabGroupMemberResponse
{
    public required string Message { get; init; }
}

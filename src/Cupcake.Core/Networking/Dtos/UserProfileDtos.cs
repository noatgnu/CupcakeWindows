namespace Cupcake.Core.Networking.Dtos;

public sealed record UserProfileDto
{
    public required long Id { get; init; }

    public required string Username { get; init; }

    public required string Email { get; init; }

    public required string FirstName { get; init; }

    public required string LastName { get; init; }

    public required bool IsStaff { get; init; }

    public required bool IsSuperuser { get; init; }

    public required bool IsActive { get; init; }

    public string? DateJoined { get; init; }

    public string? LastLogin { get; init; }

    public required bool HasOrcid { get; init; }

    public string? OrcidId { get; init; }

    public string? OrcidName { get; init; }
}

public sealed class UpdateProfileRequest
{
    public string? FirstName { get; init; }

    public string? LastName { get; init; }

    public string? Email { get; init; }

    public string? CurrentPassword { get; init; }
}

public sealed record UpdateProfileResponse
{
    public required string Message { get; init; }

    public required UserProfileDto User { get; init; }
}

public sealed class ChangePasswordRequest
{
    public required string CurrentPassword { get; init; }

    public required string NewPassword { get; init; }

    public required string ConfirmPassword { get; init; }
}

public sealed record ChangePasswordResponse
{
    public required string Message { get; init; }
}

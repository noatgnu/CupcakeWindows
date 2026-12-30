namespace Cupcake.Core.Auth;

public sealed class LoginRequest
{
    public required string Username { get; init; }

    public required string Password { get; init; }

    public bool RememberMe { get; init; }
}

public sealed class LoginResponse
{
    public required string AccessToken { get; init; }

    public required string RefreshToken { get; init; }

    public required AuthUserDto User { get; init; }
}

public sealed record AuthUserDto
{
    public required long Id { get; init; }

    public required string Username { get; init; }

    public required string Email { get; init; }

    public required string FirstName { get; init; }

    public required string LastName { get; init; }

    public required bool IsStaff { get; init; }

    public required bool IsSuperuser { get; init; }
}

public sealed class RefreshTokenRequest
{
    public required string Refresh { get; init; }
}

public sealed class RefreshTokenResponse
{
    public required string Access { get; init; }

    public string? Refresh { get; init; }
}

public sealed class ExchangeAuthCodeRequest
{
    public required string AuthCode { get; init; }
}

public sealed record DeviceTokenCreateRequest
{
    public required string Label { get; init; }

    public string Description { get; init; } = "";

    public string Permission { get; init; } = "write";

    public string? ExpiresAt { get; init; }
}

public sealed class DeviceTokenDto
{
    public required long Id { get; init; }

    public required string Token { get; init; }

    public required string Label { get; init; }

    public required string Description { get; init; }

    public required string Permission { get; init; }

    public required bool Enabled { get; init; }

    public required long User { get; init; }

    public required string Username { get; init; }

    public required string CreatedAt { get; init; }

    public string? LastUsedAt { get; init; }

    public string? ExpiresAt { get; init; }

    public required bool IsExpired { get; init; }
}

public sealed record UpdateDeviceTokenRequest
{
    public string? Label { get; init; }

    public string? Description { get; init; }

    public string? Permission { get; init; }
}

public sealed class RotateDeviceTokenResponse
{
    public required string Token { get; init; }
}

public sealed record ToggleDeviceTokenResponse
{
    public required bool Enabled { get; init; }
}

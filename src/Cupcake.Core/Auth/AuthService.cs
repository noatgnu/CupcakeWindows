using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using Cupcake.Core.Networking;

namespace Cupcake.Core.Auth;

public sealed class AuthService(ApiClient client)
{
    private const int DeviceTokenPageSize = 100;

    public static AuthenticationHeaderValue DeviceAuthorization(string token) => new("DeviceToken", token);

    public Uri OrcidLoginUrl() => client.UrlFor("auth/orcid/login/", [new("client_type", "mobile")]);

    public Task<LoginResponse> LoginAsync(string username, string password, CancellationToken cancellationToken = default) =>
        client.SendAsync<LoginRequest, LoginResponse>(
            HttpMethod.Post,
            "auth/login/",
            new LoginRequest { Username = username, Password = password },
            cancellationToken: cancellationToken);

    public Task<LoginResponse> ExchangeAuthCodeAsync(string authCode, CancellationToken cancellationToken = default) =>
        client.SendAsync<ExchangeAuthCodeRequest, LoginResponse>(
            HttpMethod.Post,
            "auth/exchange-code/",
            new ExchangeAuthCodeRequest { AuthCode = authCode },
            cancellationToken: cancellationToken);

    public Task<RefreshTokenResponse> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default) =>
        client.SendAsync<RefreshTokenRequest, RefreshTokenResponse>(
            HttpMethod.Post,
            "auth/token/refresh/",
            new RefreshTokenRequest { Refresh = refreshToken },
            cancellationToken: cancellationToken);

    public async Task<DeviceTokenDto> CreateDeviceTokenAsync(
        LoginResponse login,
        string label,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await CreateDeviceTokenAsync(login.AccessToken, label, cancellationToken).ConfigureAwait(false);
        }
        catch (ApiHttpException exception) when (exception.StatusCode == HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshAsync(login.RefreshToken, cancellationToken).ConfigureAwait(false);
            return await CreateDeviceTokenAsync(refreshed.Access, label, cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task RevokeDeviceTokenAsync(string token, CancellationToken cancellationToken = default)
    {
        var authorization = DeviceAuthorization(token);
        var offset = 0;
        while (true)
        {
            var page = await client.GetAsync<PaginatedResponse<DeviceTokenDto>>(
                "device-tokens/",
                [
                    new("offset", offset.ToString(CultureInfo.InvariantCulture)),
                    new("limit", DeviceTokenPageSize.ToString(CultureInfo.InvariantCulture)),
                ],
                authorization,
                cancellationToken).ConfigureAwait(false);
            if (page.Results.FirstOrDefault(candidate => candidate.Token == token) is { } match)
            {
                await client.SendNoContentAsync(
                    HttpMethod.Delete,
                    $"device-tokens/{match.Id}/",
                    authorization: authorization,
                    cancellationToken: cancellationToken).ConfigureAwait(false);
                return;
            }

            offset += page.Results.Count;
            if (page.Next is null || page.Results.Count == 0)
            {
                return;
            }
        }
    }

    private Task<DeviceTokenDto> CreateDeviceTokenAsync(string accessToken, string label, CancellationToken cancellationToken) =>
        client.SendAsync<DeviceTokenCreateRequest, DeviceTokenDto>(
            HttpMethod.Post,
            "device-tokens/",
            new DeviceTokenCreateRequest { Label = label },
            authorization: new AuthenticationHeaderValue("Bearer", accessToken),
            cancellationToken: cancellationToken);
}

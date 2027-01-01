using System.Net.Http.Headers;
using System.Net.WebSockets;
using Cupcake.Core.Auth;
using Cupcake.Core.Networking;

namespace Cupcake.Core.Tests.Backend;

public sealed class BackendContext(HttpClient httpClient, Uri baseUrl, CancellationToken cancellationToken)
{
    public const string Username = "recorder";
    public const string Password = "cupcake-test-password";

    private AuthenticationHeaderValue? authorization;

    public ApiClient Client { get; } = new(httpClient, baseUrl);

    public AuthService Auth => new(Client);

    public ApiClient CreateSignedInClient() => new(httpClient, baseUrl, authorization);

    public CancellationToken CancellationToken { get; } = cancellationToken;

    public static async Task<WebSocket> ConnectNeverAsync(Uri address, string origin, CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.Infinite, cancellationToken);
        throw new WebSocketException();
    }

    public async Task<DeviceTokenDto> SignInAsync()
    {
        var login = await Auth.LoginAsync(Username, Password, CancellationToken);
        var token = await Auth.CreateDeviceTokenAsync(login, "Cupcake Windows (TESTS)", CancellationToken);
        authorization = AuthService.DeviceAuthorization(token.Token);
        return token;
    }

    public Task<T> GetAsync<T>(string path, params KeyValuePair<string, string>[] query) =>
        Client.GetAsync<T>(path, query, authorization, CancellationToken);

    public Task<PaginatedResponse<T>> ListAsync<T>(string path) => GetAsync<PaginatedResponse<T>>(path, new KeyValuePair<string, string>("limit", "50"));

    public Task<TResponse> PostAsync<TBody, TResponse>(string path, TBody body) =>
        Client.SendAsync<TBody, TResponse>(HttpMethod.Post, path, body, null, authorization, CancellationToken);

    public Task<TResponse> PatchAsync<TBody, TResponse>(string path, TBody body) =>
        Client.SendAsync<TBody, TResponse>(HttpMethod.Patch, path, body, null, authorization, CancellationToken);

    public Task<T> UploadAsync<T>(string path, MultipartForm form) =>
        Client.SendMultipartAsync<T>(path, form, null, authorization, CancellationToken);

    public Task DeleteAsync(string path) =>
        Client.SendNoContentAsync(HttpMethod.Delete, path, null, authorization, CancellationToken);
}

using System.Net.Http.Headers;
using Cupcake.Core.Auth;
using Cupcake.Core.Networking;
using Xunit;

namespace Cupcake.App.UITests;

internal sealed class TestServer : IDisposable
{
    private readonly HttpClient http;
    private readonly ApiClient client;
    private readonly AuthenticationHeaderValue authorization;

    private TestServer(HttpClient http, ApiClient client, AuthenticationHeaderValue authorization)
    {
        this.http = http;
        this.client = client;
        this.authorization = authorization;
    }

    public static async Task<TestServer> SignInAsync(Uri server)
    {
        var cancellation = TestContext.Current.CancellationToken;
        var http = new HttpClient();
        var client = new ApiClient(http, server);
        var auth = new AuthService(client);
        var login = await auth.LoginAsync("recorder", "cupcake-test-password", cancellation);
        var device = await auth.CreateDeviceTokenAsync(login, "Cupcake Windows (UI TESTS)", cancellation);
        return new TestServer(http, client, AuthService.DeviceAuthorization(device.Token));
    }

    public Task<TResponse> PostAsync<TBody, TResponse>(string path, TBody body) =>
        client.SendAsync<TBody, TResponse>(HttpMethod.Post, path, body, null, authorization, TestContext.Current.CancellationToken);

    public Task<TResponse> GetAsync<TResponse>(string path, string key, string value) =>
        client.GetAsync<TResponse>(path, [new(key, value)], authorization, TestContext.Current.CancellationToken);

    public async Task DeleteAsync(string path)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, new Uri(client.BaseUrl, path));
        request.Headers.Authorization = authorization;
        using var response = await http.SendAsync(request, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public void Dispose() => http.Dispose();
}

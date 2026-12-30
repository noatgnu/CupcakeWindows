using System.Net;
using Cupcake.Core.Auth;
using Cupcake.Core.Networking;
using Xunit;

namespace Cupcake.Core.Tests.Auth;

public sealed class AccountSessionTests : IDisposable
{
    private const string User =
        """{"id": 1, "username": "ada", "email": "a@example.org", "first_name": "Ada", "last_name": "L", "is_staff": false, "is_superuser": false}""";

    private static readonly Uri Server = new("https://lab.example.org/api/v1/");
    private readonly string directory = Directory.CreateTempSubdirectory("cupcake-tests-").FullName;
    private readonly MemoryCredentials credentials = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private string InstancesFile => Path.Combine(directory, "data", "instances.json");

    public void Dispose() => Directory.Delete(directory, recursive: true);

    [Fact]
    public async Task SignInIsRememberedPerServerAndSignOutRevokesTheToken()
    {
        var handler = Backend();
        var session = Session(handler);
        await session.SignInAsync(Server, "ada", "pw", Cancellation);
        var id = session.ActiveInstance!.Id;
        await session.SignInAsync(new Uri("https://other.example.org/api/v1/"), "ada", "pw", Cancellation);
        await session.SignInAsync(Server, "ada", "pw", Cancellation);

        Assert.Equal(id, session.ActiveInstance.Id);
        Assert.Equal(2, new InstanceRegistry(InstancesFile).Load().Instances.Count);
        Assert.DoesNotContain("device-1", await File.ReadAllTextAsync(InstancesFile, Cancellation), StringComparison.Ordinal);

        var restarted = Session(handler);
        Assert.True(restarted.Restore());
        Assert.Equal("ada", restarted.ActiveInstance?.User?.Username);
        handler.Requests.Clear();
        await restarted.SignOutAsync();

        Assert.Equal(
            [
                "GET https://lab.example.org/api/v1/device-tokens/?offset=0&limit=100 DeviceToken device-1",
                "GET https://lab.example.org/api/v1/device-tokens/?offset=1&limit=100 DeviceToken device-1",
                "DELETE https://lab.example.org/api/v1/device-tokens/7/ DeviceToken device-1",
            ],
            handler.Requests);
        Assert.Null(credentials.Load(id));
        Assert.False(Session(handler).Restore());
    }

    [Fact]
    public async Task ExpiredLoginTokenIsRefreshedOnce()
    {
        var handler = Backend(expiredAccessToken: "access-1");
        await Session(handler).SignInAsync(Server, "ada", "pw", Cancellation);

        Assert.Equal(
            [
                "POST https://lab.example.org/api/v1/auth/login/ none",
                "POST https://lab.example.org/api/v1/device-tokens/ Bearer access-1",
                "POST https://lab.example.org/api/v1/auth/token/refresh/ none",
                "POST https://lab.example.org/api/v1/device-tokens/ Bearer access-2",
            ],
            handler.Requests);
    }

    [Fact]
    public async Task FailedSignInLeavesNothingBehind()
    {
        var session = Session(new StubHandler((_, _) => StubHandler.Json("""{"error": "Invalid credentials"}""", HttpStatusCode.Unauthorized)));

        await Assert.ThrowsAsync<ApiHttpException>(() => session.SignInAsync(Server, "ada", "bad", Cancellation));

        Assert.Null(session.ActiveInstance);
        Assert.Empty(credentials.Tokens);
        Assert.False(File.Exists(InstancesFile));
    }

    [Fact]
    public async Task SignsOutOnThisDeviceWhenTheServerIsUnreachable()
    {
        await Session(Backend()).SignInAsync(Server, "ada", "pw", Cancellation);
        var offline = Session(new StubHandler((_, _) => throw new HttpRequestException("offline")));
        Assert.True(offline.Restore());

        await offline.SignOutAsync();

        Assert.Empty(credentials.Tokens);
        Assert.Null(offline.Client);
    }

    [Fact]
    public void AnUnreadableServerListIsKeptAside()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(InstancesFile)!);
        File.WriteAllText(InstancesFile, "{broken");

        Assert.Empty(new InstanceRegistry(InstancesFile).Load().Instances);
        Assert.Equal("{broken", File.ReadAllText(Assert.Single(Directory.GetFiles(Path.GetDirectoryName(InstancesFile)!, "*.unreadable"))));
    }

    private static StubHandler Backend(string? expiredAccessToken = null)
    {
        static string Token(int id, string token) =>
            $$"""{"id": {{id}}, "token": "{{token}}", "label": "x", "description": "", "permission": "write", "enabled": true, "user": 1, "username": "ada", "created_at": "2026-12-30T10:00:00Z", "is_expired": false}""";

        return new StubHandler((request, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (request.Method == HttpMethod.Delete)
            {
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            if (request.Method == HttpMethod.Get)
            {
                return StubHandler.Json(request.RequestUri.Query.Contains("offset=0", StringComparison.Ordinal)
                    ? $$"""{"count": 2, "next": "https://lab.example.org/x", "results": [{{Token(6, "other")}}]}"""
                    : $$"""{"count": 2, "next": null, "results": [{{Token(7, "device-1")}}]}""");
            }

            if (path.EndsWith("/login/", StringComparison.Ordinal))
            {
                return StubHandler.Json($$"""{"access_token": "access-1", "refresh_token": "refresh-1", "user": {{User}}}""");
            }

            if (path.EndsWith("/refresh/", StringComparison.Ordinal))
            {
                return StubHandler.Json("""{"access": "access-2", "refresh": "refresh-2"}""");
            }

            return request.Headers.Authorization?.Parameter == expiredAccessToken
                ? StubHandler.Json("""{"detail": "Token is expired"}""", HttpStatusCode.Unauthorized)
                : StubHandler.Json(Token(7, "device-1"), HttpStatusCode.Created);
        });
    }

    private AccountSession Session(HttpMessageHandler handler) =>
        new(new HttpClient(handler), new InstanceRegistry(InstancesFile), credentials, "Cupcake Windows (TESTS)", TimeProvider.System);

    private sealed class MemoryCredentials : ICredentialStore
    {
        public Dictionary<Guid, string> Tokens { get; } = [];

        public string? Load(Guid instanceId) => Tokens.GetValueOrDefault(instanceId);

        public void Save(Guid instanceId, string token) => Tokens[instanceId] = token;

        public void Delete(Guid instanceId) => Tokens.Remove(instanceId);
    }
}

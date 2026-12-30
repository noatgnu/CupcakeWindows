using System.Net;
using System.Runtime.InteropServices;
using Cupcake.Core.Auth;
using Cupcake.Core.Networking;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Storage;
using Microsoft.Data.Sqlite;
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

    private LocalDataPaths NotebookRoot => new(Path.Combine(directory, "notebooks"));

    private string InstancesFile => Path.Combine(directory, "data", "instances.json");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(directory, recursive: true);
    }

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
    public async Task ACredentialStoreFailureIsReportedAndTheNewTokenIsRevoked()
    {
        var handler = Backend();
        var session = Session(handler);
        credentials.BeforeSave = () => throw new COMException("vault");

        var failure = await Assert.ThrowsAsync<AccountStorageException>(() => session.SignInAsync(Server, "ada", "pw", Cancellation));

        Assert.Equal("Cupcake couldn't save your sign-in on this computer.", failure.Message);
        Assert.IsType<COMException>(failure.InnerException);
        Assert.Null(session.ActiveInstance);
        Assert.False(File.Exists(InstancesFile));
        Assert.Equal("DELETE https://lab.example.org/api/v1/device-tokens/7/ DeviceToken device-1", handler.Requests[^1]);
    }

    [Fact]
    public async Task AFailedServerListSaveLeavesNoNewCredential()
    {
        var session = Session(Backend());
        credentials.BeforeSave = BlockServerList;

        await Assert.ThrowsAsync<AccountStorageException>(() => session.SignInAsync(Server, "ada", "pw", Cancellation));

        Assert.Empty(credentials.Tokens);
        Assert.Null(session.ActiveInstance);
        Assert.Empty(Directory.GetFiles(NotebookRoot.RootDirectory, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task AFailedServerListSaveKeepsTheEarlierCredential()
    {
        var session = Session(Backend());
        await session.SignInAsync(Server, "ada", "pw", Cancellation);
        var id = session.ActiveInstance!.Id;
        credentials.Tokens[id] = "earlier";
        credentials.BeforeSave = BlockServerList;

        await Assert.ThrowsAsync<AccountStorageException>(() => session.SignInAsync(Server, "ada", "pw", Cancellation));

        Assert.Equal("earlier", credentials.Tokens[id]);
        Assert.Equal(id, session.ActiveInstance?.Id);
    }

    [Fact]
    public async Task AFailedSignOutIsReportedAndCanBeRetried()
    {
        var session = Session(Backend());
        await session.SignInAsync(Server, "ada", "pw", Cancellation);
        credentials.BeforeDelete = () => throw new COMException("vault");

        await Assert.ThrowsAsync<AccountStorageException>(session.SignOutAsync);

        Assert.NotNull(session.ActiveInstance);
        Assert.False(Session(Backend()).Restore());
        credentials.BeforeDelete = null;
        await session.SignOutAsync();
        Assert.Empty(credentials.Tokens);
        Assert.Null(session.ActiveInstance);
    }

    [Fact]
    public async Task TheActiveClientCarriesTheDeviceTokenAndTheReplacedTokenIsRevoked()
    {
        var handler = Backend();
        var session = Session(handler);
        await session.SignInAsync(Server, "ada", "pw", Cancellation);
        credentials.Tokens[session.ActiveInstance!.Id] = "other";
        handler.Requests.Clear();

        await session.SignInAsync(Server, "ada", "pw", Cancellation);
        await session.Client!.GetBytesAsync("projects/", cancellationToken: Cancellation);

        Assert.Equal(
            [
                "POST https://lab.example.org/api/v1/auth/login/ none",
                "POST https://lab.example.org/api/v1/device-tokens/ Bearer access-1",
                "GET https://lab.example.org/api/v1/device-tokens/?offset=0&limit=100 DeviceToken other",
                "DELETE https://lab.example.org/api/v1/device-tokens/6/ DeviceToken other",
                "GET https://lab.example.org/api/v1/projects/ DeviceToken device-1",
            ],
            handler.Requests);
    }

    [Fact]
    public async Task TheLastUsedNotebookIsReopened()
    {
        var session = Session(Backend());
        Assert.False(session.Restore());
        session.ContinueOffline();
        Assert.Equal(NotebookRoot.StandaloneNotebook, Restarted().Notebook!.Paths);

        await session.SignInAsync(Server, "ada", "pw", Cancellation);
        var instance = session.ActiveInstance!;
        Assert.Equal(NotebookRoot.ServerNotebook(instance.Id), Restarted().Notebook!.Paths);
        using (var context = session.Notebook!.CreateContext())
        {
            Assert.Equal((1L, "ada"), (context.InstanceMetadata.Single().CurrentUserId, context.InstanceMetadata.Single().Username));
        }

        await session.SignOutAsync();
        Assert.False(Session(Backend()).Restore());
        session.OpenInstance(instance);
        var signedOut = Restarted();
        Assert.Equal(instance.Id, signedOut.ActiveInstance?.Id);
        Assert.False(signedOut.IsSignedIn);
        using (var context = signedOut.Notebook!.CreateContext())
        {
            Assert.Null(context.InstanceMetadata.Single().CurrentUserId);
        }

        session.Leave();
        Assert.Null(session.Notebook);
        Assert.False(Session(Backend()).Restore());

        AccountSession Restarted()
        {
            var restarted = Session(Backend());
            Assert.True(restarted.Restore());
            return restarted;
        }
    }

    [Fact]
    public async Task FailuresWhileReopeningAreReported()
    {
        await Session(Backend()).SignInAsync(Server, "ada", "pw", Cancellation);
        credentials.BeforeLoad = () => throw new COMException("vault");
        Assert.Equal(
            "Cupcake couldn't read your saved sign-in on this computer.",
            Assert.Throws<AccountStorageException>(() => Session(Backend()).Restore()).Message);

        credentials.BeforeLoad = null;
        var id = new InstanceRegistry(InstancesFile).Load().ActiveInstanceId!.Value;
        SqliteConnection.ClearAllPools();
        await File.WriteAllTextAsync(NotebookRoot.ServerNotebook(id).DatabaseFile, new string('x', 5000), Cancellation);
        Assert.StartsWith(
            "Cupcake couldn't open this notebook.",
            Assert.Throws<AccountStorageException>(() => Session(Backend()).Restore()).Message,
            StringComparison.Ordinal);

        File.Delete(InstancesFile);
        Directory.CreateDirectory(InstancesFile);
        Assert.Empty(Session(Backend()).LoadKnownInstances());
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

    private void BlockServerList()
    {
        var folder = Path.GetDirectoryName(InstancesFile)!;
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }

        File.WriteAllText(folder, "");
    }

    private AccountSession Session(HttpMessageHandler handler) =>
        new(new HttpClient(handler), new InstanceRegistry(InstancesFile), credentials, new NotebookLibrary(NotebookRoot), "Cupcake Windows (TESTS)", TimeProvider.System);

    private sealed class MemoryCredentials : ICredentialStore
    {
        public Dictionary<Guid, string> Tokens { get; } = [];

        public Action? BeforeSave { get; set; }

        public Action? BeforeDelete { get; set; }

        public Action? BeforeLoad { get; set; }

        public string? Load(Guid instanceId)
        {
            BeforeLoad?.Invoke();
            return Tokens.GetValueOrDefault(instanceId);
        }

        public void Save(Guid instanceId, string token)
        {
            var beforeSave = BeforeSave;
            BeforeSave = null;
            beforeSave?.Invoke();
            Tokens[instanceId] = token;
        }

        public void Delete(Guid instanceId)
        {
            BeforeDelete?.Invoke();
            Tokens.Remove(instanceId);
        }
    }
}

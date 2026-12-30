using System.Net;
using System.Runtime.InteropServices;
using Cupcake.Core.Auth;
using Cupcake.Core.Networking;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Storage;
using Cupcake.Core.Sync;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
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
        var id = session.ActiveAccount!.Key;
        await session.SignInAsync(new Uri("https://other.example.org/api/v1/"), "ada", "pw", Cancellation);
        await session.SignInAsync(Server, "ada", "pw", Cancellation);

        Assert.Equal(id, session.ActiveAccount.Key);
        Assert.Equal(2, new InstanceRegistry(InstancesFile).Load().Instances.Count);
        Assert.DoesNotContain("device-1", await File.ReadAllTextAsync(InstancesFile, Cancellation), StringComparison.Ordinal);

        var restarted = Session(handler);
        Assert.True(restarted.Restore());
        Assert.Equal("ada", restarted.ActiveAccount?.User.Username);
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

        Assert.Null(session.ActiveAccount);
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
        Assert.Null(session.ActiveAccount);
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
        Assert.Null(session.ActiveAccount);
        Assert.Empty(Directory.GetFiles(NotebookRoot.RootDirectory, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task AFailedServerListSaveKeepsTheEarlierCredential()
    {
        var session = Session(Backend());
        await session.SignInAsync(Server, "ada", "pw", Cancellation);
        var id = session.ActiveAccount!.Key;
        credentials.Tokens[id] = "earlier";
        credentials.BeforeSave = BlockServerList;

        await Assert.ThrowsAsync<AccountStorageException>(() => session.SignInAsync(Server, "ada", "pw", Cancellation));

        Assert.Equal("earlier", credentials.Tokens[id]);
        Assert.Equal(id, session.ActiveAccount?.Key);
    }

    [Fact]
    public async Task AFailedSignOutIsReportedAndCanBeRetried()
    {
        var session = Session(Backend());
        await session.SignInAsync(Server, "ada", "pw", Cancellation);
        credentials.BeforeDelete = () => throw new COMException("vault");

        await Assert.ThrowsAsync<AccountStorageException>(session.SignOutAsync);

        Assert.NotNull(session.ActiveAccount);
        Assert.False(Session(Backend()).Restore());
        credentials.BeforeDelete = null;
        await session.SignOutAsync();
        Assert.Empty(credentials.Tokens);
        Assert.Null(session.ActiveAccount);
    }

    [Fact]
    public async Task TheActiveClientCarriesTheDeviceTokenAndTheReplacedTokenIsRevoked()
    {
        var handler = Backend();
        var session = Session(handler);
        await session.SignInAsync(Server, "ada", "pw", Cancellation);
        credentials.Tokens[session.ActiveAccount!.Key] = "other";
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
        var account = session.ActiveAccount!;
        Assert.Equal(NotebookRoot.ServerNotebook(account.Instance.Id, 1), Restarted().Notebook!.Paths);
        using (var context = session.Notebook!.CreateContext())
        {
            Assert.Equal((1L, "ada"), (context.InstanceMetadata.Single().CurrentUserId, context.InstanceMetadata.Single().Username));
        }

        await session.SignOutAsync();
        Assert.False(Session(Backend()).Restore());

        await session.SignInAsync(Server, "ada", "pw", Cancellation);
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
    public async Task EachUserOfAServerHasTheirOwnNotebookAndToken()
    {
        var session = Session(Backend());
        await session.SignInAsync(Server, "ada", "pw", Cancellation);
        var ada = session.ActiveAccount!;
        AddProject(session, "Ada's");

        await session.SignInAsync(Server, "bob", "pw", Cancellation);
        var bob = session.ActiveAccount!;

        Assert.Equal(ada.Instance.Id, bob.Instance.Id);
        Assert.Equal((1L, 2L), (ada.User.Id, bob.User.Id));
        Assert.Empty(ProjectNames(session));
        AddProject(session, "Bob's");
        Assert.Equal("device-1", credentials.Tokens[ada.Key]);
        Assert.Equal("device-bob", credentials.Tokens[bob.Key]);
        Assert.Equal(["ada on lab.example.org", "bob on lab.example.org"], session.LoadKnownAccounts().Select(account => account.Title).Order());

        Assert.True(session.TryOpenAccount(ada));
        Assert.Equal(["Ada's"], ProjectNames(session));
        Assert.True(session.TryOpenAccount(bob));
        Assert.Equal(["Bob's"], ProjectNames(session));
    }

    [Fact]
    public async Task ASignedOutUsersNotebookStaysClosedUntilTheySignIn()
    {
        var handler = Backend();
        var session = Session(handler);
        await session.SignInAsync(Server, "ada", "pw", Cancellation);
        var ada = session.ActiveAccount!;
        AddProject(session, "Ada's");
        await session.SignInAsync(Server, "bob", "pw", Cancellation);
        Assert.DoesNotContain(handler.Requests, request => request.StartsWith("DELETE", StringComparison.Ordinal));
        var bob = session.ActiveAccount!;
        Assert.True(session.TryOpenAccount(ada));

        await session.SignOutAsync();

        Assert.False(session.TryOpenAccount(ada));
        Assert.Null(session.Notebook);
        Assert.False(Session(Backend()).Restore());
        Assert.Equal("device-bob", credentials.Tokens[bob.Key]);
        await session.SignInAsync(Server, "ada", "pw", Cancellation);
        Assert.Equal(["Ada's"], ProjectNames(session));
    }

    [Fact]
    public async Task ANotebookIsClosedWhenAnotherIsOpenedOrItIsLeft()
    {
        var session = Session(Backend());
        await session.SignInAsync(Server, "ada", "pw", Cancellation);
        var library = new NotebookLibrary(NotebookRoot);
        AddProject(session, "Ada's");
        var ada = session.ActiveAccount!;

        session.ContinueOffline();
        library.DiscardServer(ada.Key);
        Assert.False(library.HasServerNotebook(ada.Key));

        AddProject(session, "Offline");
        session.Leave();
        Directory.Delete(NotebookRoot.StandaloneNotebook.Directory, recursive: true);
        Assert.False(File.Exists(NotebookRoot.StandaloneNotebook.DatabaseFile));
    }

    [Fact]
    public async Task ServersSavedWithoutUsersAreStillRead()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(InstancesFile)!);
        var id = Guid.NewGuid();
        await File.WriteAllTextAsync(
            InstancesFile,
            $$"""{"instances": [{"id": "{{id}}", "label": "lab", "baseUrl": "{{Server}}", "lastUsername": "ada"}], "activeInstanceId": "{{id}}"}""",
            Cancellation);
        var session = Session(Backend());

        Assert.False(session.Restore());
        Assert.Empty(session.LoadKnownAccounts());
        await session.SignInAsync(Server, "ada", "pw", Cancellation);
        Assert.Equal(id, session.ActiveAccount?.Instance.Id);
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
        var id = new InstanceRegistry(InstancesFile).Load().Active!.Instance.Id;
        SqliteConnection.ClearAllPools();
        await File.WriteAllTextAsync(NotebookRoot.ServerNotebook(id, 1).DatabaseFile, new string('x', 5000), Cancellation);
        Assert.StartsWith(
            "Cupcake couldn't open this notebook.",
            Assert.Throws<AccountStorageException>(() => Session(Backend()).Restore()).Message,
            StringComparison.Ordinal);

        File.Delete(InstancesFile);
        Directory.CreateDirectory(InstancesFile);
        Assert.Empty(Session(Backend()).LoadKnownAccounts());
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

        return new StubHandler((request, body) =>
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

            if (path.EndsWith("/login/", StringComparison.Ordinal) && body.Contains("\"bob\"", StringComparison.Ordinal))
            {
                var bob = User.Replace("\"id\": 1", "\"id\": 2", StringComparison.Ordinal).Replace("\"ada\"", "\"bob\"", StringComparison.Ordinal);
                return StubHandler.Json($$"""{"access_token": "access-bob", "refresh_token": "refresh-bob", "user": {{bob}}}""");
            }

            if (path.EndsWith("/login/", StringComparison.Ordinal))
            {
                return StubHandler.Json($$"""{"access_token": "access-1", "refresh_token": "refresh-1", "user": {{User}}}""");
            }

            if (path.EndsWith("/refresh/", StringComparison.Ordinal))
            {
                return StubHandler.Json("""{"access": "access-2", "refresh": "refresh-2"}""");
            }

            if (request.Headers.Authorization?.Parameter == "access-bob")
            {
                return StubHandler.Json(Token(8, "device-bob"), HttpStatusCode.Created);
            }

            return request.Headers.Authorization?.Parameter == expiredAccessToken
                ? StubHandler.Json("""{"detail": "Token is expired"}""", HttpStatusCode.Unauthorized)
                : StubHandler.Json(Token(7, "device-1"), HttpStatusCode.Created);
        });
    }

    [Fact]
    public async Task ForgettingAnAccountRemovesItsNotebookSignInAndEntry()
    {
        var handler = Backend();
        var session = Session(handler);
        await session.SignInAsync(Server, "bob", "pw", Cancellation);
        await session.SignInAsync(Server, "ada", "pw", Cancellation);
        var ada = session.ActiveAccount!;
        var folder = session.Notebook!.Paths.Directory;
        Assert.False(await session.HasUnsyncedChangesAsync(ada));
        using (var context = session.Notebook.CreateContext())
        {
            await context.EnqueueAsync(OutboxOperationType.CreateProject, Guid.NewGuid(), Cancellation);
            await context.SaveChangesAsync(Cancellation);
        }

        session.Leave();
        Assert.True(await session.HasUnsyncedChangesAsync(ada));
        handler.Requests.Clear();
        await session.ForgetAsync(ada);

        Assert.False(Directory.Exists(folder));
        Assert.False(credentials.Tokens.ContainsKey(ada.Key));
        Assert.Equal(["bob"], session.LoadKnownAccounts().Select(account => account.User.Username));
        Assert.Contains("DELETE https://lab.example.org/api/v1/device-tokens/7/ DeviceToken device-1", handler.Requests);
        await session.ForgetAsync(session.LoadKnownAccounts()[0]);
        Assert.Empty(new InstanceRegistry(InstancesFile).Load().Instances);
    }

    [Fact]
    public async Task ForgettingTheOpenAccountClosesItEvenWithoutAConnection()
    {
        await Session(Backend()).SignInAsync(Server, "ada", "pw", Cancellation);
        var session = Session(new StubHandler((_, _) => throw new HttpRequestException("offline")));
        Assert.True(session.Restore());

        await session.ForgetAsync(session.ActiveAccount!);

        Assert.Null(session.ActiveAccount);
        Assert.Null(session.Sync);
        Assert.Empty(credentials.Tokens);
        Assert.False(Session(Backend()).Restore());
    }

    [Fact]
    public async Task LookingForUnsyncedChangesOnlyReadsTheNotebook()
    {
        var session = Session(Backend());
        await session.SignInAsync(Server, "ada", "pw", Cancellation);
        var account = session.ActiveAccount!;
        var paths = session.Notebook!.Paths;
        using (var context = session.Notebook.CreateContext())
        {
            await context.Database.ExecuteSqlRawAsync(
                "DELETE FROM __EFMigrationsHistory WHERE MigrationId LIKE '%ImportedRecords'", Cancellation);
        }

        session.Leave();
        SqliteConnection.ClearAllPools();
        var before = await File.ReadAllBytesAsync(paths.DatabaseFile, Cancellation);

        Assert.False(await session.HasUnsyncedChangesAsync(account));

        Assert.Equal(before, await File.ReadAllBytesAsync(paths.DatabaseFile, Cancellation));
        Assert.False(File.Exists(paths.DatabaseFile + ".before-update"));
    }

    [Fact]
    public async Task ANotebookThatCannotBeDeletedStaysListedAndCanBeForgottenLater()
    {
        var session = Session(Backend());
        await session.SignInAsync(Server, "ada", "pw", Cancellation);
        var account = session.ActiveAccount!;
        var folder = session.Notebook!.Paths.Directory;
        session.Leave();
        var obstacle = folder + ".discarded";
        await File.WriteAllTextAsync(obstacle, "", Cancellation);

        await Assert.ThrowsAsync<AccountStorageException>(() => session.ForgetAsync(account));

        Assert.True(Directory.Exists(folder));
        Assert.Equal("device-1", credentials.Tokens[account.Key]);
        Assert.Equal(["ada"], session.LoadKnownAccounts().Select(known => known.User.Username));
        File.Delete(obstacle);
        await session.ForgetAsync(account);
        Assert.False(Directory.Exists(folder));
        Assert.Empty(credentials.Tokens);
        Assert.Empty(session.LoadKnownAccounts());
    }

    [Fact]
    public async Task ADamagedNotebookCountsAsHavingUnsyncedChanges()
    {
        var session = Session(Backend());
        await session.SignInAsync(Server, "ada", "pw", Cancellation);
        var account = session.ActiveAccount!;
        var file = session.Notebook!.Paths.DatabaseFile;
        session.Leave();
        SqliteConnection.ClearAllPools();
        File.Delete($"{file}-wal");
        File.Delete($"{file}-shm");
        await File.WriteAllTextAsync(file, new string('x', 5000), Cancellation);

        Assert.True(await session.HasUnsyncedChangesAsync(account));
        await session.ForgetAsync(account);
        Assert.False(File.Exists(file));
    }

    [Fact]
    public async Task WorkingOfflineIsRememberedPerNotebook()
    {
        var session = Session(Backend());
        await session.SignInAsync(Server, "ada", "pw", Cancellation);
        session.SetWorkOffline(true);
        Assert.True(session.Client!.ForceOffline);

        var restarted = Session(Backend());
        Assert.True(restarted.Restore());
        Assert.True(restarted.Client!.ForceOffline);
        restarted.SetWorkOffline(false);

        Assert.False(restarted.Client.ForceOffline);
        Assert.True(restarted.Restore());
        Assert.False(restarted.Client.ForceOffline);
    }

    [Fact]
    public async Task OfflineWorkIsOfferedOnceToASignedInAccount()
    {
        var session = Session(Backend());
        session.ContinueOffline();
        AddProject(session, "Kinases");
        Assert.Equal(0, await session.CountOfflineItemsAsync(Cancellation));

        await session.SignInAsync(Server, "ada", "pw", Cancellation);
        Assert.Equal(1, await session.CountOfflineItemsAsync(Cancellation));
        await session.ImportOfflineItemsAsync(Cancellation);

        Assert.Equal(0, await session.CountOfflineItemsAsync(Cancellation));
        Assert.Equal(["Kinases"], ProjectNames(session));
        Assert.Equal(OutboxOperationType.CreateProject, Assert.Single(await session.Sync!.Changes.ListAsync(Cancellation)).OperationType);
        session.ContinueOffline();
        Assert.Equal(["Kinases"], ProjectNames(session));
    }

    private static void AddProject(AccountSession session, string name)
    {
        using var context = session.Notebook!.CreateContext();
        context.Add(new CachedProject { ProjectName = name });
        context.SaveChanges();
    }

    private static List<string> ProjectNames(AccountSession session)
    {
        using var context = session.Notebook!.CreateContext();
        return [.. context.Projects.Select(project => project.ProjectName)];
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
        public Dictionary<AccountKey, string> Tokens { get; } = [];

        public Action? BeforeSave { get; set; }

        public Action? BeforeDelete { get; set; }

        public Action? BeforeLoad { get; set; }

        public string? Load(AccountKey account)
        {
            BeforeLoad?.Invoke();
            return Tokens.GetValueOrDefault(account);
        }

        public void Save(AccountKey account, string token)
        {
            var beforeSave = BeforeSave;
            BeforeSave = null;
            beforeSave?.Invoke();
            Tokens[account] = token;
        }

        public void Delete(AccountKey account)
        {
            BeforeDelete?.Invoke();
            Tokens.Remove(account);
        }
    }
}

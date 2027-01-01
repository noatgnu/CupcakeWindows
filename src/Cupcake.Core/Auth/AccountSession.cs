using System.Data.Common;
using Cupcake.Core.Metadata.Documents;
using Cupcake.Core.Networking;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Reference;
using Cupcake.Core.Storage;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Auth;

public sealed class AccountSession(
    HttpClient httpClient,
    InstanceRegistry registry,
    ICredentialStore credentials,
    NotebookLibrary notebooks,
    string deviceLabel,
    TimeProvider timeProvider)
{
    private const string ReadFailure = "Cupcake couldn't read your saved sign-in on this computer.";
    private const string SaveFailure = "Cupcake couldn't save your sign-in on this computer.";
    private const string RemoveFailure = "Cupcake couldn't remove your sign-in from this computer. Try again.";
    private const string SwitchFailure = "Cupcake couldn't switch notebooks. Try again.";
    private const string ForgetFailure = "Cupcake couldn't remove this notebook from this computer. Try again.";
    private const string ImportFailure = "Cupcake couldn't import your offline work. Nothing was removed from your offline notebook.";
    private const string OfflineFailure = "Cupcake couldn't save this setting.";
    private static readonly TimeSpan RevokeTimeout = TimeSpan.FromSeconds(10);

    private Task stoppedSync = Task.CompletedTask;

    public ViewPreferences Preferences => notebooks.Preferences;

    public SdrfDocuments Documents => notebooks.Documents;

    public ReferenceStore Reference => notebooks.Reference;

    public KnownAccount? ActiveAccount { get; private set; }

    public ApiClient? Client { get; private set; }

    public Notebook? Notebook { get; private set; }

    public NotebookSync? Sync { get; private set; }

    public IReadOnlyList<KnownAccount> LoadKnownAccounts() =>
        Guard(ReadFailure, () => registry.Load().Accounts.OrderByDescending(account => account.User.LastSignedInAt).ToList());

    public bool Restore() => Guard(ReadFailure, () =>
    {
        var list = registry.Load();
        if (list.Active is { } account)
        {
            if (credentials.Load(account.Key) is not { } token)
            {
                return false;
            }

            Activate(account, token, notebooks.OpenServer(account.Key));
            return true;
        }

        if (list.WorksOffline)
        {
            ActivateStandalone(notebooks.OpenStandalone());
            return true;
        }

        return false;
    });

    public void ContinueOffline() => Guard(SwitchFailure, () =>
    {
        var notebook = notebooks.OpenStandalone();
        registry.Save(registry.Load() with { ActiveInstanceId = null, ActiveUserId = null, WorksOffline = true });
        ActivateStandalone(notebook);
        return true;
    });

    public bool TryOpenAccount(KnownAccount account) => Guard(SwitchFailure, () =>
    {
        if (credentials.Load(account.Key) is not { } token)
        {
            return false;
        }

        var notebook = notebooks.OpenServer(account.Key);
        registry.Save(registry.Load() with
        {
            ActiveInstanceId = account.Instance.Id,
            ActiveUserId = account.User.Id,
            WorksOffline = false,
        });
        Activate(account, token, notebook);
        return true;
    });

    public void Leave() => Guard(SwitchFailure, () =>
    {
        registry.Save(registry.Load() with { ActiveInstanceId = null, ActiveUserId = null, WorksOffline = false });
        Deactivate();
        return true;
    });

    public void SetWorkOffline(bool worksOffline) => Guard(OfflineFailure, () =>
    {
        if (Client is { } client && Notebook is { } notebook)
        {
            using var context = notebook.CreateContext();
            var metadata = context.InstanceMetadata.Single();
            metadata.IsForceOffline = worksOffline;
            context.SaveChanges();
            client.ForceOffline = worksOffline;
        }

        return true;
    });

    public Task<int> CountOfflineItemsAsync(CancellationToken cancellationToken = default) =>
        WithOfflineWorkAsync(import => import.CountAsync(cancellationToken));

    public Task ImportOfflineItemsAsync(CancellationToken cancellationToken = default) =>
        WithOfflineWorkAsync(async import =>
        {
            await import.ImportAsync(cancellationToken).ConfigureAwait(false);
            return 0;
        });

    public async Task<bool> HasUnsyncedChangesAsync(KnownAccount account)
    {
        if (!notebooks.HasServerNotebook(account.Key))
        {
            return false;
        }

        if (ActiveAccount?.Key == account.Key && Notebook is { } open)
        {
            try
            {
                using var context = open.CreateContext();
                return await context.OutboxEntries.AnyAsync().ConfigureAwait(false);
            }
            catch (DbException)
            {
                return true;
            }
        }

        await stoppedSync.ConfigureAwait(false);
        return notebooks.HasUnsentChanges(account.Key);
    }

    public async Task ForgetAsync(KnownAccount account)
    {
        if (ActiveAccount?.Key == account.Key)
        {
            Leave();
        }

        await stoppedSync.ConfigureAwait(false);
        var token = Guard(ForgetFailure, () =>
        {
            var saved = credentials.Load(account.Key);
            var list = registry.Load();
            registry.Save(Without(list, account));
            try
            {
                credentials.Delete(account.Key);
                notebooks.DiscardServer(account.Key);
            }
            catch
            {
                Attempt(() => registry.Save(list), []);
                Attempt(() => PutBack(account.Key, saved), []);
                throw;
            }

            return saved;
        });
        if (token is not null)
        {
            var client = new ApiClient(httpClient, account.Instance.BaseUrl, AuthService.DeviceAuthorization(token));
            await RevokeQuietlyAsync(new AuthService(client), token).ConfigureAwait(false);
        }
    }

    public async Task SignInAsync(Uri baseUrl, string username, string password, CancellationToken cancellationToken = default)
    {
        var service = new AuthService(new ApiClient(httpClient, baseUrl));
        var login = await service.LoginAsync(username, password, cancellationToken).ConfigureAwait(false);
        await CompleteAsync(service, baseUrl, login, cancellationToken).ConfigureAwait(false);
    }

    public async Task SignInWithAuthCodeAsync(Uri baseUrl, string authCode, CancellationToken cancellationToken = default)
    {
        var service = new AuthService(new ApiClient(httpClient, baseUrl));
        var login = await service.ExchangeAuthCodeAsync(authCode, cancellationToken).ConfigureAwait(false);
        await CompleteAsync(service, baseUrl, login, cancellationToken).ConfigureAwait(false);
    }

    public async Task SignOutAsync()
    {
        if (ActiveAccount is not { } account || Client is not { } client)
        {
            return;
        }

        await (Sync?.StopAsync() ?? Task.CompletedTask).ConfigureAwait(false);
        var failures = new List<Exception>();
        string? token = null;
        Attempt(() => token = credentials.Load(account.Key), failures);
        if (token is not null)
        {
            await RevokeQuietlyAsync(new AuthService(client), token).ConfigureAwait(false);
        }

        Attempt(() => credentials.Delete(account.Key), failures);
        Attempt(
            () => registry.Save(registry.Load() with { ActiveInstanceId = null, ActiveUserId = null, WorksOffline = false }),
            failures);
        if (failures.Count > 0)
        {
            Sync?.Resume();
            throw new AccountStorageException(RemoveFailure, failures[0]);
        }

        Deactivate();
    }

    private static InstanceList Without(InstanceList list, KnownAccount account) => list with
    {
        Instances =
        [
            .. list.Instances
                .Select(instance => instance.Id == account.Instance.Id
                    ? instance with { Users = [.. instance.Users.Where(user => user.Id != account.User.Id)] }
                    : instance)
                .Where(instance => instance.Users.Count > 0),
        ],
    };

    private static T Guard<T>(string message, Func<T> action)
    {
        try
        {
            return action();
        }
        catch (Exception exception)
        {
            throw StorageFailure(message, exception);
        }
    }

    private static AccountStorageException StorageFailure(string message, Exception exception) =>
        new(exception is NotebookUnavailableException ? exception.Message : message, exception);

    private static void Attempt(Action action, List<Exception> failures)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            failures.Add(exception);
        }
    }

    private static async Task RevokeQuietlyAsync(AuthService service, string token)
    {
        using var timeout = new CancellationTokenSource(RevokeTimeout);
        try
        {
            await service.RevokeDeviceTokenAsync(token, timeout.Token).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is ApiException or OperationCanceledException)
        {
        }
    }

    private static void SaveUser(Notebook notebook, Uri baseUrl, AuthUserDto user)
    {
        using var context = notebook.CreateContext();
        var metadata = context.InstanceMetadata.SingleOrDefault();
        if (metadata is null)
        {
            metadata = new InstanceMetadata();
            context.Add(metadata);
        }

        metadata.CurrentUserId = user.Id;
        metadata.IsStaff = user.IsStaff;
        metadata.BaseUrlString = baseUrl.AbsoluteUri;
        metadata.Username = user.Username;
        metadata.Email = user.Email;
        metadata.FirstName = user.FirstName;
        metadata.LastName = user.LastName;
        context.SaveChanges();
    }

    private static string DisplayName(AuthUserDto user)
    {
        var name = $"{user.FirstName} {user.LastName}".Trim();
        return name.Length == 0 ? user.Username : name;
    }

    private async Task<T> WithOfflineWorkAsync<T>(Func<NotebookImport, Task<T>> work)
        where T : struct
    {
        if (ActiveAccount is null || Notebook is not { } target || !notebooks.HasStandaloneNotebook)
        {
            return default;
        }

        try
        {
            var source = notebooks.OpenStandalone();
            try
            {
                return await Task.Run(() => work(new NotebookImport(source, target))).ConfigureAwait(false);
            }
            finally
            {
                source.Close();
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw StorageFailure(ImportFailure, exception);
        }
    }

    private async Task CompleteAsync(AuthService service, Uri baseUrl, LoginResponse login, CancellationToken cancellationToken)
    {
        var deviceToken = await service.CreateDeviceTokenAsync(login, deviceLabel, cancellationToken).ConfigureAwait(false);
        string? replacedToken;
        try
        {
            replacedToken = Remember(baseUrl, login.User, deviceToken.Token);
        }
        catch (Exception exception)
        {
            await RevokeQuietlyAsync(service, deviceToken.Token).ConfigureAwait(false);
            throw StorageFailure(SaveFailure, exception);
        }

        if (replacedToken is not null && replacedToken != deviceToken.Token)
        {
            await RevokeQuietlyAsync(service, replacedToken).ConfigureAwait(false);
        }
    }

    private string? Remember(Uri baseUrl, AuthUserDto user, string token)
    {
        var list = registry.Load();
        var known = list.Instances.FirstOrDefault(instance => instance.BaseUrl == baseUrl)
            ?? new KnownInstance { Id = Guid.NewGuid(), Label = baseUrl.Host, BaseUrl = baseUrl };
        var knownUser = new KnownUser
        {
            Id = user.Id,
            Username = user.Username,
            DisplayName = DisplayName(user),
            LastSignedInAt = timeProvider.GetUtcNow(),
        };
        var instance = known with { Users = [.. known.Users.Where(other => other.Id != user.Id), knownUser] };
        var account = new KnownAccount(instance, knownUser);
        var previousToken = credentials.Load(account.Key);
        var hadNotebook = notebooks.HasServerNotebook(account.Key);
        Notebook? notebook = null;
        try
        {
            notebook = notebooks.OpenServer(account.Key);
            SaveUser(notebook, baseUrl, user);
            credentials.Save(account.Key, token);
            registry.Save(new InstanceList
            {
                Instances = [.. list.Instances.Where(other => other.Id != instance.Id), instance],
                ActiveInstanceId = instance.Id,
                ActiveUserId = user.Id,
            });
        }
        catch
        {
            Attempt(() => PutBack(account.Key, previousToken), []);
            if (!hadNotebook)
            {
                Attempt(() => notebook?.Close(), []);
                Attempt(() => notebooks.DiscardServer(account.Key), []);
            }

            throw;
        }

        Activate(account, token, notebook);
        return previousToken;
    }

    private void PutBack(AccountKey account, string? token)
    {
        if (token is null)
        {
            credentials.Delete(account);
        }
        else
        {
            credentials.Save(account, token);
        }
    }

    private void Activate(KnownAccount account, string token, Notebook notebook)
    {
        bool worksOffline;
        using (var context = notebook.CreateContext())
        {
            worksOffline = context.InstanceMetadata.Any(metadata => metadata.IsForceOffline);
        }

        ReplaceNotebook(notebook);
        ActiveAccount = account;
        Client = new ApiClient(httpClient, account.Instance.BaseUrl, AuthService.DeviceAuthorization(token)) { ForceOffline = worksOffline };
        NotebookSync? sync = null;
        sync = new NotebookSync(Client, notebook, change => new SdrfAttachments(notebooks.Documents, sync!).FollowAsync(change));
        Sync = sync;
    }

    private void ActivateStandalone(Notebook notebook)
    {
        ReplaceNotebook(notebook);
        ActiveAccount = null;
        Client = null;
    }

    private void Deactivate()
    {
        ReplaceNotebook(null);
        ActiveAccount = null;
        Client = null;
    }

    private void ReplaceNotebook(Notebook? next)
    {
        var previous = Notebook;
        Notebook = next;
        stoppedSync = StopSyncAsync(Sync, stoppedSync, previous?.Paths == next?.Paths ? null : previous);
        Sync = null;
    }

    private static async Task StopSyncAsync(NotebookSync? sync, Task earlier, Notebook? closing)
    {
        if (sync is not null)
        {
            await sync.StopAsync().ConfigureAwait(false);
        }

        closing?.Close();
        await earlier.ConfigureAwait(false);
    }
}

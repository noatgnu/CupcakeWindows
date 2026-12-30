using Cupcake.Core.Networking;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;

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
    private static readonly TimeSpan RevokeTimeout = TimeSpan.FromSeconds(10);

    public KnownAccount? ActiveAccount { get; private set; }

    public ApiClient? Client { get; private set; }

    public Notebook? Notebook { get; private set; }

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
            throw new AccountStorageException(RemoveFailure, failures[0]);
        }

        Deactivate();
    }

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
        ReplaceNotebook(notebook);
        ActiveAccount = account;
        Client = new ApiClient(httpClient, account.Instance.BaseUrl, AuthService.DeviceAuthorization(token));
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
        if (previous is not null && previous.Paths != next?.Paths)
        {
            previous.Close();
        }
    }
}

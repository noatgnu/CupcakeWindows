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

    public KnownInstance? ActiveInstance { get; private set; }

    public ApiClient? Client { get; private set; }

    public Notebook? Notebook { get; private set; }

    public bool IsSignedIn { get; private set; }

    public IReadOnlyList<KnownInstance> LoadKnownInstances() =>
        Guard(ReadFailure, () => registry.Load().Instances.OrderByDescending(instance => instance.LastSignedInAt).ToList());

    public bool Restore() => Guard(ReadFailure, () =>
    {
        var list = registry.Load();
        if (list.Active is { } instance)
        {
            Activate(instance, credentials.Load(instance.Id), notebooks.OpenServer(instance.Id));
            return true;
        }

        if (list.WorksOffline)
        {
            Activate(null, null, notebooks.OpenStandalone());
            return true;
        }

        return false;
    });

    public void ContinueOffline() => Guard(SwitchFailure, () =>
    {
        var notebook = notebooks.OpenStandalone();
        registry.Save(registry.Load() with { ActiveInstanceId = null, WorksOffline = true });
        Activate(null, null, notebook);
        return true;
    });

    public void OpenInstance(KnownInstance instance) => Guard(SwitchFailure, () =>
    {
        var token = credentials.Load(instance.Id);
        var notebook = notebooks.OpenServer(instance.Id);
        registry.Save(registry.Load() with { ActiveInstanceId = instance.Id, WorksOffline = false });
        Activate(instance, token, notebook);
        return true;
    });

    public void Leave() => Guard(SwitchFailure, () =>
    {
        registry.Save(registry.Load() with { ActiveInstanceId = null, WorksOffline = false });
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
        if (ActiveInstance is not { } instance || Client is not { } client)
        {
            return;
        }

        var failures = new List<Exception>();
        string? token = null;
        Attempt(() => token = credentials.Load(instance.Id), failures);
        if (token is not null)
        {
            await RevokeQuietlyAsync(new AuthService(client), token).ConfigureAwait(false);
        }

        Attempt(() => SaveUser(Notebook, instance.BaseUrl, null), []);
        Attempt(() => credentials.Delete(instance.Id), failures);
        Attempt(() => registry.Save(registry.Load() with { ActiveInstanceId = null, WorksOffline = false }), failures);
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

    private static void SaveUser(Notebook? notebook, Uri baseUrl, AuthUserDto? user)
    {
        if (notebook is null)
        {
            return;
        }

        using var context = notebook.CreateContext();
        var metadata = context.InstanceMetadata.SingleOrDefault();
        if (metadata is null)
        {
            metadata = new InstanceMetadata();
            context.Add(metadata);
        }

        metadata.CurrentUserId = user?.Id;
        metadata.IsStaff = user?.IsStaff ?? false;
        metadata.BaseUrlString = baseUrl.AbsoluteUri;
        metadata.Username = user?.Username;
        metadata.Email = user?.Email;
        metadata.FirstName = user?.FirstName;
        metadata.LastName = user?.LastName;
        context.SaveChanges();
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
        var known = list.Instances.FirstOrDefault(instance => instance.BaseUrl == baseUrl);
        var instance = (known ?? new KnownInstance { Id = Guid.NewGuid(), Label = baseUrl.Host, BaseUrl = baseUrl }) with
        {
            LastUsername = user.Username,
            LastSignedInAt = timeProvider.GetUtcNow(),
            User = user,
        };
        var previousToken = credentials.Load(instance.Id);
        Notebook? notebook = null;
        try
        {
            notebook = notebooks.OpenServer(instance.Id);
            SaveUser(notebook, baseUrl, user);
            credentials.Save(instance.Id, token);
            registry.Save(new InstanceList
            {
                Instances = [.. list.Instances.Where(other => other.Id != instance.Id), instance],
                ActiveInstanceId = instance.Id,
            });
        }
        catch
        {
            Attempt(() => PutBack(instance.Id, previousToken), []);
            if (known is null)
            {
                Attempt(() => notebook?.Close(), []);
                Attempt(() => notebooks.DiscardServer(instance.Id), []);
            }

            throw;
        }

        Activate(instance, token, notebook);
        return previousToken;
    }

    private void PutBack(Guid instanceId, string? token)
    {
        if (token is null)
        {
            credentials.Delete(instanceId);
        }
        else
        {
            credentials.Save(instanceId, token);
        }
    }

    private void Activate(KnownInstance? instance, string? token, Notebook notebook)
    {
        ActiveInstance = instance;
        IsSignedIn = token is not null;
        Client = instance is null
            ? null
            : new ApiClient(httpClient, instance.BaseUrl, token is null ? null : AuthService.DeviceAuthorization(token));
        Notebook = notebook;
    }

    private void Deactivate()
    {
        ActiveInstance = null;
        IsSignedIn = false;
        Client = null;
        Notebook = null;
    }
}

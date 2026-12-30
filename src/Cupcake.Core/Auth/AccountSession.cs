using Cupcake.Core.Networking;

namespace Cupcake.Core.Auth;

public sealed class AccountSession(
    HttpClient httpClient,
    InstanceRegistry registry,
    ICredentialStore credentials,
    string deviceLabel,
    TimeProvider timeProvider)
{
    private static readonly TimeSpan RevokeTimeout = TimeSpan.FromSeconds(10);

    public KnownInstance? ActiveInstance { get; private set; }

    public ApiClient? Client { get; private set; }

    public KnownInstance? MostRecentInstance =>
        registry.Load().Instances.OrderByDescending(instance => instance.LastSignedInAt).FirstOrDefault();

    public bool Restore()
    {
        if (registry.Load().Active is not { } instance || credentials.Load(instance.Id) is null)
        {
            return false;
        }

        Activate(instance);
        return true;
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

        Attempt(() => credentials.Delete(instance.Id), failures);
        Attempt(() => registry.Save(registry.Load() with { ActiveInstanceId = null }), failures);
        if (failures.Count > 0)
        {
            throw new AccountStorageException("Cupcake couldn't remove your sign-in from this computer. Try again.", failures[0]);
        }

        ActiveInstance = null;
        Client = null;
    }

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

    private async Task CompleteAsync(AuthService service, Uri baseUrl, LoginResponse login, CancellationToken cancellationToken)
    {
        var deviceToken = await service.CreateDeviceTokenAsync(login, deviceLabel, cancellationToken).ConfigureAwait(false);
        KnownInstance instance;
        try
        {
            instance = Remember(baseUrl, login.User, deviceToken.Token);
        }
        catch (Exception exception)
        {
            await RevokeQuietlyAsync(service, deviceToken.Token).ConfigureAwait(false);
            throw new AccountStorageException("Cupcake couldn't save your sign-in on this computer.", exception);
        }

        Activate(instance);
    }

    private KnownInstance Remember(Uri baseUrl, AuthUserDto user, string token)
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
        try
        {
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
            throw;
        }

        return instance;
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

    private void Activate(KnownInstance instance)
    {
        ActiveInstance = instance;
        Client = new ApiClient(httpClient, instance.BaseUrl);
    }
}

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

        if (credentials.Load(instance.Id) is { } token)
        {
            using var timeout = new CancellationTokenSource(RevokeTimeout);
            try
            {
                await new AuthService(client).RevokeDeviceTokenAsync(token, timeout.Token).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is ApiException or OperationCanceledException)
            {
            }
        }

        credentials.Delete(instance.Id);
        registry.Save(registry.Load() with { ActiveInstanceId = null });
        ActiveInstance = null;
        Client = null;
    }

    private async Task CompleteAsync(AuthService service, Uri baseUrl, LoginResponse login, CancellationToken cancellationToken)
    {
        var deviceToken = await service.CreateDeviceTokenAsync(login, deviceLabel, cancellationToken).ConfigureAwait(false);
        var list = registry.Load();
        var known = list.Instances.FirstOrDefault(instance => instance.BaseUrl == baseUrl);
        var instance = (known ?? new KnownInstance { Id = Guid.NewGuid(), Label = baseUrl.Host, BaseUrl = baseUrl }) with
        {
            LastUsername = login.User.Username,
            LastSignedInAt = timeProvider.GetUtcNow(),
            User = login.User,
        };
        credentials.Save(instance.Id, deviceToken.Token);
        registry.Save(new InstanceList
        {
            Instances = [.. list.Instances.Where(other => other.Id != instance.Id), instance],
            ActiveInstanceId = instance.Id,
        });
        Activate(instance);
    }

    private void Activate(KnownInstance instance)
    {
        ActiveInstance = instance;
        Client = new ApiClient(httpClient, instance.BaseUrl);
    }
}

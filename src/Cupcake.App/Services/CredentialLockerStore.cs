using Cupcake.Core.Auth;
using Windows.Security.Credentials;

namespace Cupcake.App.Services;

public sealed class CredentialLockerStore : ICredentialStore
{
    private const string UserName = "device-token";
    private const int ElementNotFound = unchecked((int)0x80070490);
    private readonly PasswordVault vault = new();

    public string? Load(Guid instanceId)
    {
        if (Find(instanceId) is not { } credential)
        {
            return null;
        }

        credential.RetrievePassword();
        return credential.Password;
    }

    public void Save(Guid instanceId, string token) =>
        vault.Add(new PasswordCredential(ResourceFor(instanceId), UserName, token));

    public void Delete(Guid instanceId)
    {
        if (Find(instanceId) is { } credential)
        {
            vault.Remove(credential);
        }
    }

    private static string ResourceFor(Guid instanceId) => $"Cupcake/{instanceId:D}";

    private PasswordCredential? Find(Guid instanceId)
    {
        try
        {
            return vault.Retrieve(ResourceFor(instanceId), UserName);
        }
        catch (Exception exception) when (exception.HResult == ElementNotFound)
        {
            return null;
        }
    }
}

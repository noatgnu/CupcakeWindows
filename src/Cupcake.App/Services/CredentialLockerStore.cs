using Cupcake.Core.Auth;
using Windows.Security.Credentials;

namespace Cupcake.App.Services;

public sealed class CredentialLockerStore : ICredentialStore
{
    private const string UserName = "device-token";
    private const int ElementNotFound = unchecked((int)0x80070490);
    private readonly PasswordVault vault = new();

    public string? Load(AccountKey account)
    {
        if (Find(account) is not { } credential)
        {
            return null;
        }

        credential.RetrievePassword();
        return credential.Password;
    }

    public void Save(AccountKey account, string token) =>
        vault.Add(new PasswordCredential(ResourceFor(account), UserName, token));

    public void Delete(AccountKey account)
    {
        if (Find(account) is { } credential)
        {
            vault.Remove(credential);
        }
    }

    private static string ResourceFor(AccountKey account) => $"Cupcake/{account.InstanceId:D}/{account.UserId}";

    private PasswordCredential? Find(AccountKey account)
    {
        try
        {
            return vault.Retrieve(ResourceFor(account), UserName);
        }
        catch (Exception exception) when (exception.HResult == ElementNotFound)
        {
            return null;
        }
    }
}

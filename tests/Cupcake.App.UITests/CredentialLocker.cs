using Cupcake.Core.Auth;
using Windows.Security.Credentials;

namespace Cupcake.App.UITests;

public static class CredentialLocker
{
    public static bool HasToken(KnownAccount account) => Tokens(account).Any();

    public static void RemoveAll(IEnumerable<KnownAccount> accounts)
    {
        var vault = new PasswordVault();
        foreach (var credential in accounts.SelectMany(Tokens))
        {
            vault.Remove(credential);
        }
    }

    private static IEnumerable<PasswordCredential> Tokens(KnownAccount account) =>
        new PasswordVault().RetrieveAll().Where(credential => credential.Resource == $"Cupcake/{account.Instance.Id:D}/{account.User.Id}");
}

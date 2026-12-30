using Cupcake.Core.Auth;
using Windows.Security.Credentials;

namespace Cupcake.App.UITests;

public static class CredentialLocker
{
    public static bool HasToken(KnownInstance instance) => Tokens(instance).Any();

    public static void RemoveAll(IEnumerable<KnownInstance> instances)
    {
        var vault = new PasswordVault();
        foreach (var credential in instances.SelectMany(Tokens))
        {
            vault.Remove(credential);
        }
    }

    private static IEnumerable<PasswordCredential> Tokens(KnownInstance instance) =>
        new PasswordVault().RetrieveAll().Where(credential => credential.Resource == $"Cupcake/{instance.Id:D}");
}

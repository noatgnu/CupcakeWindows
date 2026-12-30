namespace Cupcake.Core.Auth;

public interface ICredentialStore
{
    string? Load(AccountKey account);

    void Save(AccountKey account, string token);

    void Delete(AccountKey account);
}

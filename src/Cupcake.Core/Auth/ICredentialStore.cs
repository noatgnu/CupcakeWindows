namespace Cupcake.Core.Auth;

public interface ICredentialStore
{
    string? Load(Guid instanceId);

    void Save(Guid instanceId, string token);

    void Delete(Guid instanceId);
}

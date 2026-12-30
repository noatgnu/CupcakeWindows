namespace Cupcake.Core.Auth;

public sealed record KnownAccount(KnownInstance Instance, KnownUser User)
{
    public AccountKey Key => new(Instance.Id, User.Id);

    public string Title => $"{User.Username} on {Instance.Label}";

    public string ForgetTitle => $"Forget {Title}";

    public string ForgetQuestion => $"{ForgetTitle}?";
}

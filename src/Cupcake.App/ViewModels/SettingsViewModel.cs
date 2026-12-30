using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cupcake.App.Services;
using Cupcake.Core.Auth;

namespace Cupcake.App.ViewModels;

public sealed partial class SettingsViewModel(AccountSession session, IAppNavigator navigator) : ObservableObject
{
    public bool IsSignedIn { get; } = session.ActiveInstance is not null;

    public bool IsOffline => !IsSignedIn;

    public string AccountName { get; } = session.ActiveInstance?.User is { } user ? FullName(user) : "Working offline";

    public string AccountDetail { get; } = session.ActiveInstance is { } instance
        ? $"{instance.LastUsername} on {instance.BaseUrl.AbsoluteUri}"
        : "Your notebook stays on this computer.";

    private static string FullName(AuthUserDto user)
    {
        var name = $"{user.FirstName} {user.LastName}".Trim();
        return name.Length == 0 ? user.Username : name;
    }

    [RelayCommand]
    private async Task SignOutAsync()
    {
        await session.SignOutAsync();
        navigator.ShowSignIn();
    }

    [RelayCommand]
    private void SignIn() => navigator.ShowSignIn();
}

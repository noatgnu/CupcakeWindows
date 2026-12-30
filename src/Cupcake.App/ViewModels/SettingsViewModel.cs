using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cupcake.App.Services;
using Cupcake.Core.Auth;

namespace Cupcake.App.ViewModels;

public sealed partial class SettingsViewModel(AccountSession session, IAppNavigator navigator) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string ErrorMessage { get; set; } = "";

    public bool HasError => ErrorMessage.Length > 0;

    public bool IsSignedIn { get; } = session.IsSignedIn;

    public string LeaveLabel => IsSignedIn ? "Switch Notebook" : "Sign In";

    public string AccountName { get; } = session.ActiveInstance?.User is { } user ? FullName(user) : "Working offline";

    public string AccountDetail { get; } = session.ActiveInstance is { } instance
        ? $"{(session.IsSignedIn ? instance.LastUsername : "Signed out")} on {instance.BaseUrl.AbsoluteUri}"
        : "Your notebook stays on this computer.";

    private static string FullName(AuthUserDto user)
    {
        var name = $"{user.FirstName} {user.LastName}".Trim();
        return name.Length == 0 ? user.Username : name;
    }

    [RelayCommand]
    private async Task SignOutAsync()
    {
        ErrorMessage = "";
        try
        {
            await session.SignOutAsync();
            navigator.ShowSignIn();
        }
        catch (AccountStorageException exception)
        {
            ErrorMessage = exception.Message;
        }
    }

    [RelayCommand]
    private void Leave()
    {
        ErrorMessage = "";
        try
        {
            session.Leave();
            navigator.ShowSignIn();
        }
        catch (AccountStorageException exception)
        {
            ErrorMessage = exception.Message;
        }
    }
}

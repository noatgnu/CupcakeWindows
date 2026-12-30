using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cupcake.App.Services;
using Cupcake.Core.Auth;
using Cupcake.Core.Networking;

namespace Cupcake.App.ViewModels;

public sealed partial class SignInViewModel : ObservableObject
{
    private readonly AccountSession session;
    private readonly IAppNavigator navigator;

    public SignInViewModel(AccountSession session, IAppNavigator navigator)
    {
        this.session = session;
        this.navigator = navigator;
        var recent = session.MostRecentInstance;
        ServerUrl = recent?.BaseUrl.AbsoluteUri ?? ServerAddress.Default;
        Username = recent?.LastUsername ?? "";
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SignInCommand))]
    [NotifyPropertyChangedFor(nameof(SendsPasswordUnencrypted))]
    public partial string ServerUrl { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SignInCommand))]
    public partial string Username { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SignInCommand))]
    public partial string Password { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string ErrorMessage { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    public partial bool IsSigningIn { get; set; }

    public bool HasError => ErrorMessage.Length > 0;

    public bool IsIdle => !IsSigningIn;

    public bool SendsPasswordUnencrypted =>
        ServerAddress.Parse(ServerUrl) is { } url && ServerAddress.SendsPasswordUnencrypted(url);

    private bool CanSignIn => ServerUrl.Length > 0 && Username.Length > 0 && Password.Length > 0;

    [RelayCommand(CanExecute = nameof(CanSignIn))]
    private async Task SignInAsync()
    {
        ErrorMessage = "";
        if (ServerAddress.Parse(ServerUrl) is not { } url)
        {
            ErrorMessage = "That server URL doesn't look valid.";
            return;
        }

        IsSigningIn = true;
        try
        {
            await session.SignInAsync(url, Username, Password);
            Password = "";
            navigator.ShowShell();
        }
        catch (ApiException exception)
        {
            ErrorMessage = exception.UserFacingMessage;
        }
        catch (AccountStorageException exception)
        {
            ErrorMessage = exception.Message;
        }
        finally
        {
            IsSigningIn = false;
        }
    }

    [RelayCommand]
    private void ContinueOffline() => navigator.ShowShell();
}

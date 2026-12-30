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

    public SignInViewModel(AccountSession session, IAppNavigator navigator, string errorMessage)
    {
        this.session = session;
        this.navigator = navigator;
        ErrorMessage = errorMessage;
        try
        {
            KnownAccounts = session.LoadKnownAccounts();
        }
        catch (AccountStorageException exception)
        {
            KnownAccounts = [];
            ErrorMessage = exception.Message;
        }

        var recent = KnownAccounts.FirstOrDefault();
        ServerUrl = recent?.Instance.BaseUrl.AbsoluteUri ?? ServerAddress.Default;
        Username = recent?.User.Username ?? "";
    }

    public IReadOnlyList<KnownAccount> KnownAccounts { get; }

    public bool HasKnownAccounts => KnownAccounts.Count > 0;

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
    public partial string ErrorMessage { get; set; }

    [ObservableProperty]
    public partial bool NeedsSignIn { get; set; }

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
        NeedsSignIn = false;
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
    private void ContinueOffline() => OpenNotebook(() =>
    {
        session.ContinueOffline();
        return true;
    });

    [RelayCommand]
    private void OpenAccount(KnownAccount account) => OpenNotebook(() =>
    {
        if (session.TryOpenAccount(account))
        {
            return true;
        }

        ServerUrl = account.Instance.BaseUrl.AbsoluteUri;
        Username = account.User.Username;
        Password = "";
        NeedsSignIn = true;
        return false;
    });

    private void OpenNotebook(Func<bool> open)
    {
        ErrorMessage = "";
        NeedsSignIn = false;
        try
        {
            if (open())
            {
                navigator.ShowShell();
            }
        }
        catch (AccountStorageException exception)
        {
            ErrorMessage = exception.Message;
        }
    }
}

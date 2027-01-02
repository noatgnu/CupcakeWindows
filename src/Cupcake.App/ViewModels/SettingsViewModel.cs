using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cupcake.App.Services;
using Cupcake.Core.Auth;
using Cupcake.Core.Browsing;
using Cupcake.Core.Metadata;

namespace Cupcake.App.ViewModels;

public sealed partial class SettingsViewModel(AccountSession session, IAppNavigator navigator, SyncViewModel sync, ReferenceDataViewModel reference, BrowseSource source) : ObservableObject
{
    public SyncViewModel Sync { get; } = sync;

    public ReferenceDataViewModel Reference { get; } = reference;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string ErrorMessage { get; set; } = "";

    public bool HasError => ErrorMessage.Length > 0;

    public bool IsSignedIn { get; } = session.ActiveAccount is not null;

    public string LeaveLabel => IsSignedIn ? "Switch Notebook" : "Sign In";

    public string AccountName { get; } = session.ActiveAccount?.User.DisplayName ?? "Working offline";

    public string AccountDetail { get; } = session.ActiveAccount is { } account
        ? $"{account.User.Username} on {account.Instance.BaseUrl.AbsoluteUri}"
        : "Your notebook stays on this computer.";

    public void ShowProtocolsIoAccount() => navigator.ShowRecord(new RecordLink.ProtocolsIoAccount());

    public OntologyBrowserViewModel CreateOntologyBrowser() => new(new OntologyBrowser(session.Reference, session.Preferences, source));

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

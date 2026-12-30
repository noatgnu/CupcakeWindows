using Cupcake.App.Services;
using Cupcake.App.ViewModels;
using Cupcake.Core.Auth;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Cupcake.App.Views;

public sealed partial class SignInPage : Page
{
    public SignInPage()
    {
        InitializeComponent();
    }

    public SignInViewModel? ViewModel { get; private set; }

    private void OnOpenAccount(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: KnownAccount account })
        {
            ViewModel?.OpenAccountCommand.Execute(account);
            if (ViewModel is { NeedsSignIn: true })
            {
                PasswordInput.Focus(FocusState.Programmatic);
            }
        }
    }

    private async void OnForgetAccount(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: KnownAccount account }
            && ViewModel is { } viewModel
            && await Dialogs.ConfirmAsync(this, account.ForgetQuestion, await viewModel.ForgetWarningAsync(account), "Forget"))
        {
            await viewModel.ForgetAsync(account);
        }
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        ViewModel = (SignInViewModel)e.Parameter;
        Bindings.Update();
    }
}

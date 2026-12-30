using Cupcake.App.Services;
using Cupcake.App.ViewModels;
using Cupcake.App.Views;
using Cupcake.Core.Auth;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;

namespace Cupcake.App;

public sealed partial class MainWindow : Window, IAppNavigator
{
    private readonly AccountSession session;

    public MainWindow(AccountSession session)
    {
        this.session = session;
        InitializeComponent();
        AppWindow.TitleBar.PreferredTheme = TitleBarTheme.UseDefaultAppMode;
        if (session.Restore())
        {
            ShowShell();
        }
        else
        {
            ShowSignIn();
        }
    }

    public void ShowSignIn() => Show(typeof(SignInPage), new SignInViewModel(session, this));

    public void ShowShell() => Show(typeof(ShellPage), new ShellViewModel(session, this));

    private void Show(Type page, object viewModel)
    {
        RootFrame.Navigate(page, viewModel);
        RootFrame.BackStack.Clear();
    }
}

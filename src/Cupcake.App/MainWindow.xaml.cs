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
        OpenLastNotebook();
    }

    public void ShowSignIn(string errorMessage = "") =>
        Show(typeof(SignInPage), new SignInViewModel(session, this, errorMessage));

    public void ShowShell(bool offersImport = false) =>
        Show(typeof(ShellPage), new ShellViewModel(session, this, offersImport));

    private void OpenLastNotebook()
    {
        try
        {
            if (session.Restore())
            {
                ShowShell();
            }
            else
            {
                ShowSignIn();
            }
        }
        catch (AccountStorageException exception)
        {
            ShowSignIn(exception.Message);
        }
    }

    private void Show(Type page, object viewModel)
    {
        RootFrame.Navigate(page, viewModel);
        RootFrame.BackStack.Clear();
    }
}

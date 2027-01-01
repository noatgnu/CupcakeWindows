using Cupcake.App.Services;
using Cupcake.App.ViewModels;
using Cupcake.App.Views;
using Cupcake.Core.Auth;
using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;

namespace Cupcake.App;

public sealed partial class MainWindow : Window, IAppNavigator
{
    private readonly AccountSession session;
    private readonly SdrfWindows documents;
    private readonly ReferenceDataViewModel reference;
    private readonly bool offersReferenceData;
    private ShellViewModel? shell;
    private RecordWindows? records;

    public MainWindow(AccountSession session, ReferenceDataViewModel reference, bool offersReferenceData)
    {
        this.session = session;
        this.reference = reference;
        this.offersReferenceData = offersReferenceData;
        documents = new SdrfWindows(
            new SdrfLibrary(session.Documents, session.Preferences, () => shell?.Source, session.Reference), () => shell?.Sync.ReplayAsync() ?? Task.CompletedTask);
        InitializeComponent();
        Closed += (_, _) =>
        {
            records?.CloseAll();
            documents.CloseAll();
        };
        AppWindow.TitleBar.PreferredTheme = TitleBarTheme.UseDefaultAppMode;
        OpenLastNotebook();
    }

    public void ShowSignIn(string errorMessage = "")
    {
        records?.CloseAll();
        records = null;
        shell = null;
        Show(typeof(SignInPage), new SignInViewModel(session, this, errorMessage));
    }

    public void ShowShell(bool offersImport = false) =>
        OpenShell(offersImport, offersReferenceData && !session.Preferences.HasOfferedReferenceData);

    public void ShowSdrfDocuments(DocumentWindow window) => documents.Open(window);

    public void ShowRecord(RecordLink link) => records?.Open(link);

    private void OpenLastNotebook()
    {
        try
        {
            if (session.Restore())
            {
                OpenShell(offersImport: false, offersReferenceData: false);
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

    private void OpenShell(bool offersImport, bool offersReferenceData)
    {
        records?.CloseAll();
        shell = new ShellViewModel(session, this, reference, offersImport, offersReferenceData);
        records = new RecordWindows(shell);
        Show(typeof(ShellPage), shell);
    }

    private void Show(Type page, object viewModel)
    {
        RootFrame.Navigate(page, viewModel);
        RootFrame.BackStack.Clear();
    }
}

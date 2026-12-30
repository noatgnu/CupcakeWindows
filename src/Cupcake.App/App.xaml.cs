using Cupcake.App.Services;
using Cupcake.Core.Auth;
using Cupcake.Core.Notebooks;
using Microsoft.UI.Xaml;

namespace Cupcake.App;

public partial class App : Application
{
    private Window? window;

    public App()
    {
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var paths = LaunchOptions.DataPaths(Environment.GetCommandLineArgs());
        var session = new AccountSession(
            new HttpClient(),
            new InstanceRegistry(paths.InstancesFile),
            new CredentialLockerStore(),
            new NotebookLibrary(paths),
            $"Cupcake Windows ({Environment.MachineName})",
            TimeProvider.System);
        window = new MainWindow(session);
        window.Activate();
    }
}

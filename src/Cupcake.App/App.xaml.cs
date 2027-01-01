using Cupcake.App.Services;
using Cupcake.App.ViewModels;
using Cupcake.Core.Auth;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Reference;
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
        var arguments = Environment.GetCommandLineArgs();
        var paths = LaunchOptions.DataPaths(arguments);
        var client = new HttpClient();
        var session = new AccountSession(
            client,
            new InstanceRegistry(paths.InstancesFile),
            new CredentialLockerStore(),
            new NotebookLibrary(paths),
            $"Cupcake Windows ({Environment.MachineName})",
            TimeProvider.System);
        var loader = new ReferenceLoader(
            new ReferenceRelease(client, LaunchOptions.ReferenceRelease(arguments)), session.Reference, paths.StagingDirectory);
        window = new MainWindow(session, new ReferenceDataViewModel(loader), LaunchOptions.OffersReferenceData(arguments));
        window.Activate();
    }
}

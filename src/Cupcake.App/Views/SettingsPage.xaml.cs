using Cupcake.App.Services;
using Cupcake.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Cupcake.App.Views;

public sealed partial class SettingsPage : Page
{
    public SettingsPage()
    {
        InitializeComponent();
    }

    public SettingsViewModel? ViewModel { get; private set; }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        ViewModel = (SettingsViewModel)e.Parameter;
        Bindings.Update();
    }

    private void OnReferenceData(object sender, RoutedEventArgs e) => Frame.Navigate(typeof(ReferenceDataPage), ViewModel!.Reference);

    private void OnOntologyBrowser(object sender, RoutedEventArgs e) => Frame.Navigate(typeof(OntologyBrowserPage), ViewModel!.CreateOntologyBrowser());

    private void OnProtocolsIo(object sender, RoutedEventArgs e) => ViewModel!.ShowProtocolsIoAccount();

    private async void OnRetry(object sender, RoutedEventArgs e) => await ActAsync(sender, (sync, change) => sync.RetryAsync(change));

    private async void OnKeepMine(object sender, RoutedEventArgs e) => await ActAsync(sender, (sync, change) => sync.KeepMineAsync(change));

    private async void OnUseServer(object sender, RoutedEventArgs e) => await ActAsync(sender, (sync, change) => sync.UseServerAsync(change));

    private async void OnDiscard(object sender, RoutedEventArgs e) => await ActAsync(sender, async (sync, change) =>
    {
        if (await Dialogs.ConfirmAsync(
            this,
            "Discard this change?",
            "The record stays on this device, but this change will not be sent to the server.",
            "Discard"))
        {
            await sync.DiscardAsync(change);
        }
    });

    private async Task ActAsync(object sender, Func<SyncViewModel, PendingChangeViewModel, Task> action)
    {
        if (sender is FrameworkElement { DataContext: PendingChangeViewModel change } && ViewModel is { } viewModel)
        {
            await action(viewModel.Sync, change);
        }
    }
}

using System.ComponentModel;
using Cupcake.App.Services;
using Cupcake.App.ViewModels;
using Cupcake.Core.Auth;
using Cupcake.Core.Navigation;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Cupcake.App.Views;

public sealed partial class ShellPage : Page
{
    private readonly NavigationViewItem notificationsItem;
    private readonly NavigationViewItem settingsItem;
    private readonly NavigationViewItem sdrfItem = new()
    {
        Content = "SDRF Metadata Editor", Icon = new FontIcon { Glyph = "\uE8A5" }, SelectsOnInvoked = false,
    };

    public ShellPage()
    {
        InitializeComponent();
        AddItem(Navigation.MenuItems, AppSection.Protocols, "\uE9D5");
        AddItem(Navigation.MenuItems, AppSection.Sessions, "\uE823");
        AddItem(Navigation.MenuItems, AppSection.Jobs, "\uE77F");
        AddItem(Navigation.MenuItems, AppSection.Inventory, "\uE7B8");
        AutomationProperties.SetAutomationId(sdrfItem, "SdrfEditorItem");
        Navigation.FooterMenuItems.Add(sdrfItem);
        notificationsItem = AddItem(Navigation.FooterMenuItems, AppSection.Notifications, "\uEA8F");
        settingsItem = AddItem(Navigation.FooterMenuItems, AppSection.Settings, "\uE713");
        Loaded += OnLoaded;
    }

    public ShellViewModel? ViewModel { get; private set; }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        ViewModel = (ShellViewModel)e.Parameter;
        ViewModel.Sync.PropertyChanged += OnSyncChanged;
        ViewModel.Sync.Edited += ViewModel.Timers.Reload;
        ViewModel.Timers.Finished += OnTimerFinished;
        Bindings.Update();
        Navigation.SelectedItem = Navigation.MenuItems[0];
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        (ContentFrame.Content as BrowsePage)?.ViewModel?.Dispose();
        if (ViewModel is { } viewModel)
        {
            viewModel.Sync.PropertyChanged -= OnSyncChanged;
            viewModel.Sync.Edited -= viewModel.Timers.Reload;
            viewModel.Timers.Finished -= OnTimerFinished;
            viewModel.Dispose();
        }
    }

    private static NavigationViewItem AddItem(IList<object> items, AppSection section, string glyph)
    {
        var item = new NavigationViewItem
        {
            Content = section.Label(),
            Icon = new FontIcon { Glyph = glyph },
            Tag = section,
        };
        AutomationProperties.SetAutomationId(item, $"{section}NavigationItem");
        items.Add(item);
        return item;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        var syncing = viewModel.Sync.CanSync ? viewModel.Sync.SyncNowAsync() : viewModel.Sync.ShowChangesAsync();
        if (viewModel.OffersImport)
        {
            await OfferImportAsync(viewModel);
        }

        if (viewModel.OffersReferenceData)
        {
            await OfferReferenceDataAsync(viewModel);
        }

        await syncing;
    }

    private async Task OfferImportAsync(ShellViewModel viewModel)
    {
        try
        {
            var count = await viewModel.CountOfflineItemsAsync();
            if (count > 0 && await Dialogs.ConfirmAsync(
                this,
                "Import Local Notebook?",
                $"You have {count} item{(count == 1 ? "" : "s")} created while offline. Import {(count == 1 ? "it" : "them")} to this server now?",
                "Import",
                "Not Now",
                isDestructive: false))
            {
                await viewModel.ImportOfflineItemsAsync();
            }
        }
        catch (AccountStorageException exception)
        {
            await Dialogs.ReportAsync(this, "Import Failed", exception.Message);
        }
    }

    private async Task OfferReferenceDataAsync(ShellViewModel viewModel)
    {
        viewModel.RememberReferenceOffer();
        if (await Dialogs.ConfirmAsync(
            this,
            "Preload Reference Data?",
            "Cupcake can download species, tissue, disease, and other reference data now so it's available offline later. "
                + "This works best over Wi-Fi. You can also do this anytime from Settings.",
            "Preload Now",
            "Not Now",
            isDestructive: false))
        {
            _ = viewModel.Reference.PreloadAsync();
        }
    }

    private void OnSyncChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not SyncViewModel sync)
        {
            return;
        }

        if (e.PropertyName == nameof(SyncViewModel.IsSyncing))
        {
            ViewModel?.Timers.Reload();
        }
        else if (e.PropertyName == nameof(SyncViewModel.AttentionCount))
        {
            settingsItem.InfoBadge = Count(sync.AttentionCount);
        }
        else if (e.PropertyName == nameof(SyncViewModel.UnreadNotifications))
        {
            notificationsItem.InfoBadge = Count(sync.UnreadNotifications);
        }
    }

    private void OnTimerFinished() => Attention.Request(Win32Interop.GetWindowFromWindowId(XamlRoot.ContentIslandEnvironment.AppWindowId));

    private static InfoBadge? Count(int count) => count > 0 ? new InfoBadge { Value = count } : null;

    private void OnItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        if (args.InvokedItemContainer == sdrfItem)
        {
            ViewModel?.ShowSdrfDocuments();
        }
    }

    private void OnSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItemContainer?.Tag is not AppSection section || ViewModel is null)
        {
            return;
        }

        if (section == AppSection.Settings)
        {
            ContentFrame.Navigate(typeof(SettingsPage), ViewModel.CreateSettings());
        }
        else
        {
            ContentFrame.Navigate(typeof(BrowsePage), ViewModel.CreateBrowser(section));
        }

        ContentFrame.BackStack.Clear();
    }
}

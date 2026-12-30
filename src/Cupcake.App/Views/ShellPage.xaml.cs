using Cupcake.App.ViewModels;
using Cupcake.Core.Navigation;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Cupcake.App.Views;

public sealed partial class ShellPage : Page
{
    private ShellViewModel? viewModel;

    public ShellPage()
    {
        InitializeComponent();
        AddItem(Navigation.MenuItems, AppSection.Protocols, "\uE9D5");
        AddItem(Navigation.MenuItems, AppSection.Sessions, "\uE823");
        AddItem(Navigation.MenuItems, AppSection.Jobs, "\uE77F");
        AddItem(Navigation.MenuItems, AppSection.Inventory, "\uE7B8");
        AddItem(Navigation.FooterMenuItems, AppSection.Notifications, "\uEA8F");
        AddItem(Navigation.FooterMenuItems, AppSection.Settings, "\uE713");
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        viewModel = (ShellViewModel)e.Parameter;
        Navigation.SelectedItem = Navigation.MenuItems[0];
    }

    private static void AddItem(IList<object> items, AppSection section, string glyph)
    {
        var item = new NavigationViewItem
        {
            Content = section.Label(),
            Icon = new FontIcon { Glyph = glyph },
            Tag = section,
        };
        AutomationProperties.SetAutomationId(item, $"{section}NavigationItem");
        items.Add(item);
    }

    private void OnSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItemContainer?.Tag is not AppSection section || viewModel is null)
        {
            return;
        }

        if (section == AppSection.Settings)
        {
            ContentFrame.Navigate(typeof(SettingsPage), viewModel.CreateSettings());
        }
        else
        {
            ContentFrame.Navigate(typeof(SectionPage), new SectionViewModel(section));
        }
    }
}

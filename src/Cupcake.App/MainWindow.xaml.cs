using Cupcake.App.ViewModels;
using Cupcake.App.Views;
using Cupcake.Core.Navigation;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Cupcake.App;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        AppWindow.TitleBar.PreferredTheme = TitleBarTheme.UseDefaultAppMode;
        AddItem(Navigation.MenuItems, AppSection.Protocols, "\uE9D5");
        AddItem(Navigation.MenuItems, AppSection.Sessions, "\uE823");
        AddItem(Navigation.MenuItems, AppSection.Jobs, "\uE77F");
        AddItem(Navigation.MenuItems, AppSection.Inventory, "\uE7B8");
        AddItem(Navigation.FooterMenuItems, AppSection.Notifications, "\uEA8F");
        AddItem(Navigation.FooterMenuItems, AppSection.Settings, "\uE713");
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
        if (args.SelectedItemContainer?.Tag is AppSection section)
        {
            ContentFrame.Navigate(typeof(SectionPage), new SectionViewModel(section));
        }
    }
}

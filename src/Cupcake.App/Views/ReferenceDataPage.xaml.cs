using Cupcake.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Cupcake.App.Views;

public sealed partial class ReferenceDataPage : Page
{
    public ReferenceDataPage()
    {
        InitializeComponent();
    }

    public ReferenceDataViewModel? ViewModel { get; private set; }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        ViewModel = (ReferenceDataViewModel)e.Parameter;
        Bindings.Update();
        await ViewModel.LoadAsync();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        Bindings.StopTracking();
    }

    private void OnBack(object sender, RoutedEventArgs e) => Frame.GoBack();

    private async void OnImport(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ReferenceRowViewModel row })
        {
            await row.ImportAsync();
        }
    }
}

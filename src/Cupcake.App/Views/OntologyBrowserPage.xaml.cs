using Cupcake.App.Services;
using Cupcake.App.ViewModels;
using Cupcake.Core.Browsing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Cupcake.App.Views;

public sealed partial class OntologyBrowserPage : Page
{
    private bool isShowingTerm;

    public OntologyBrowserPage()
    {
        InitializeComponent();
    }

    public OntologyBrowserViewModel? ViewModel { get; private set; }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        ViewModel = (OntologyBrowserViewModel)e.Parameter;
        Bindings.Update();
        await ViewModel.ShowDatabasesAsync();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        Bindings.StopTracking();
        ViewModel?.Dispose();
    }

    private void OnBack(object sender, RoutedEventArgs e) => Frame.GoBack();

    private async void OnTerm(object sender, RoutedEventArgs e)
    {
        if (isShowingTerm || sender is not FrameworkElement { DataContext: OntologyResult result })
        {
            return;
        }

        isShowingTerm = true;
        await RecordDialog.ShowAsync(this, new DetailViewModel(RecordPage.For(result.Term)));
        isShowingTerm = false;
    }
}

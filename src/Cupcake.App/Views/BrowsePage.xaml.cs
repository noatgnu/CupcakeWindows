using Cupcake.App.ViewModels;
using Cupcake.Core.Browsing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Cupcake.App.Views;

public sealed partial class BrowsePage : Page
{
    private const double NarrowWidth = 760;
    private static readonly GridLength ListWidth = new(360);
    private static readonly GridLength Rest = new(1, GridUnitType.Star);
    private static readonly GridLength Hidden = new(0);

    public BrowsePage()
    {
        InitializeComponent();
    }

    public BrowseViewModel? ViewModel { get; private set; }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        ViewModel = (BrowseViewModel)e.Parameter;
        ViewModel.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName is nameof(BrowseViewModel.IsNarrow) or nameof(BrowseViewModel.Detail))
            {
                Arrange(ViewModel);
            }
        };
        Bindings.Update();
        await ViewModel.OpenAsync();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        ViewModel?.Dispose();
    }

    private void Arrange(BrowseViewModel viewModel)
    {
        ListColumn.Width = !viewModel.IsNarrow ? ListWidth : viewModel.HasDetail ? Hidden : Rest;
        DetailColumn.Width = viewModel.IsNarrow && !viewModel.HasDetail ? Hidden : Rest;
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (ViewModel is { } viewModel)
        {
            viewModel.IsNarrow = e.NewSize.Width < NarrowWidth;
        }
    }

    private void OnBack() => ViewModel?.GoBack();

    private void OnLink(RecordLink link) => ViewModel?.OpenLink(link);

    private void OnCrumb(BreadcrumbBar sender, BreadcrumbBarItemClickedEventArgs args)
    {
        if (args.Item is Crumb crumb)
        {
            ViewModel?.OpenLocation(crumb);
        }
    }
}

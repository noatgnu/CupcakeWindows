using Cupcake.App.Services;
using Cupcake.App.ViewModels;
using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;

namespace Cupcake.App.Views;

public sealed partial class BrowsePage : Page
{
    private const double NarrowWidth = 760;
    private static readonly GridLength ListWidth = new(360);
    private static readonly GridLength Rest = new(1, GridUnitType.Star);
    private static readonly GridLength Hidden = new(0);

    private readonly EditFlow flow;
    private bool restoresFocus;

    public BrowsePage()
    {
        InitializeComponent();
        flow = new EditFlow(this, OnLink);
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
            else if (change.PropertyName == nameof(BrowseViewModel.Crumbs) && restoresFocus)
            {
                restoresFocus = false;
                DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, RestoreFocus);
            }
        };
        ViewModel.Moving += () => restoresFocus = true;
        Bindings.Update();
        await ViewModel.OpenAsync();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        ViewModel?.Dispose();
    }

    private bool HasFocus()
    {
        var element = FocusManager.GetFocusedElement(XamlRoot) as DependencyObject;
        while (element is not null && element != this)
        {
            if (element is ListViewItem row && RecordList.IndexFromContainer(row) < 0)
            {
                return false;
            }

            element = VisualTreeHelper.GetParent(element);
        }

        return element is not null;
    }

    private void RestoreFocus()
    {
        RecordList.UpdateLayout();
        if (!HasFocus()
            && (FocusManager.FindFirstFocusableElement(RecordList) ?? FocusManager.FindFirstFocusableElement(ListEdits)) is Control control)
        {
            control.Focus(FocusState.Programmatic);
        }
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

    private void OnWindow(RecordLink link) => ViewModel?.OpenWindow(link);

    private async void OnListEdit(EditOption option) => await EditAsync(option, null);

    private async void OnDetailEdit(EditOption option) => await EditAsync(option, ViewModel?.Detail);

    private Task EditAsync(EditOption option, DetailViewModel? edited) => ViewModel is not { } viewModel
        ? Task.CompletedTask
        : flow.RunAsync(
            viewModel.Editor,
            option,
            result => viewModel.FinishEditAsync(result, edited),
            viewModel.CreateDetail);

    private void OnCrumb(BreadcrumbBar sender, BreadcrumbBarItemClickedEventArgs args)
    {
        if (args.Item is Crumb crumb)
        {
            ViewModel?.OpenLocation(crumb);
        }
    }
}

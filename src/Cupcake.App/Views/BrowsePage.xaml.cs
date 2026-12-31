using Cupcake.App.Services;
using Cupcake.App.ViewModels;
using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Cupcake.Core.Sync;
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

    private EditOption? running;
    private Task dialogClosed = Task.CompletedTask;
    private bool restoresFocus;

    public BrowsePage()
    {
        InitializeComponent();
    }

    public event Action? Edited;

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

    private async void OnListEdit(EditOption option) => await EditAsync(option, null);

    private async void OnDetailEdit(EditOption option) => await EditAsync(option, ViewModel?.Detail);

    private async Task EditAsync(EditOption option, DetailViewModel? edited)
    {
        if (option == running || ViewModel is not { } viewModel)
        {
            return;
        }

        running = option;
        var previous = dialogClosed;
        var closed = new TaskCompletionSource();
        dialogClosed = closed.Task;
        await previous;
        try
        {
            var form = await viewModel.Editor.OpenAsync(option.Edit);
            var result = await EditDialog.ShowAsync(this, form);
            if (result?.Report is { } report)
            {
                await Dialogs.ReportAsync(this, report.Title, report.Message);
            }

            running = null;
            closed.SetResult();
            if (result is not null)
            {
                if (result.OpensPage is { } page)
                {
                    await Windows.System.Launcher.LaunchUriAsync(page);
                }

                Edited?.Invoke();
                await viewModel.FinishEditAsync(result, edited);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            await Dialogs.ReportAsync(this, $"{option.Label} didn't work", Problems.Describe(exception));
        }
        finally
        {
            if (closed.TrySetResult())
            {
                running = null;
            }
        }
    }

    private void OnCrumb(BreadcrumbBar sender, BreadcrumbBarItemClickedEventArgs args)
    {
        if (args.Item is Crumb crumb)
        {
            ViewModel?.OpenLocation(crumb);
        }
    }
}

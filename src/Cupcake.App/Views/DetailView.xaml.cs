using Cupcake.App.ViewModels;
using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Cupcake.App.Views;

public sealed partial class DetailView : UserControl
{
    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel), typeof(DetailViewModel), typeof(DetailView), new PropertyMetadata(null, (view, _) => ((DetailView)view).OnRecordChanged()));

    public static readonly DependencyProperty CanGoBackProperty = DependencyProperty.Register(
        nameof(CanGoBack), typeof(bool), typeof(DetailView), new PropertyMetadata(false));

    public DetailView()
    {
        InitializeComponent();
    }

    public event Action<RecordLink>? LinkOpened;

    public event Action? BackRequested;

    public event Action<EditOption>? EditChosen;

    public DetailViewModel? ViewModel
    {
        get => (DetailViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public bool CanGoBack
    {
        get => (bool)GetValue(CanGoBackProperty);
        set => SetValue(CanGoBackProperty, value);
    }

    private void OnRecordChanged()
    {
        Scroller.ChangeView(null, 0, null, disableAnimation: true);
        if (ViewModel is { } shown)
        {
            shown.ResumesAt = index => DispatcherQueue.TryEnqueue(() => ScrollTo(shown, index));
        }
    }

    private void ScrollTo(DetailViewModel shown, int index)
    {
        if (ViewModel == shown && index < shown.Items.Count)
        {
            var item = Repeater.GetOrCreateElement(index);
            UpdateLayout();
            item.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false, VerticalAlignmentRatio = 0 });
        }
    }

    private void OnEdit(EditOption option) => EditChosen?.Invoke(option);

    private void OnReagent(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { Tag: StepLine { Edit: { } edit } line } box)
        {
            box.IsChecked = line.IsDone;
            EditChosen?.Invoke(edit);
        }
    }

    private void OnVariation(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: StepLine { Edit: { } edit } })
        {
            EditChosen?.Invoke(edit);
        }
    }

    private void OnBack(object sender, RoutedEventArgs e) => BackRequested?.Invoke();

    private void OnLink(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: RecordLink link })
        {
            LinkOpened?.Invoke(link);
        }
    }
}

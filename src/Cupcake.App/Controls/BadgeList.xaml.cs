using Cupcake.Core.Browsing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Cupcake.App.Controls;

public sealed partial class BadgeList : UserControl
{
    public static readonly DependencyProperty BadgesProperty = DependencyProperty.Register(
        nameof(Badges), typeof(IReadOnlyList<Badge>), typeof(BadgeList), new PropertyMetadata(null, (view, _) => ((BadgeList)view).Update()));

    public BadgeList()
    {
        InitializeComponent();
        Update();
    }

    public IReadOnlyList<Badge>? Badges
    {
        get => (IReadOnlyList<Badge>?)GetValue(BadgesProperty);
        set => SetValue(BadgesProperty, value);
    }

    private void Update()
    {
        List.ItemsSource = Badges?.ToList();
        Visibility = Badges is { Count: > 0 } ? Visibility.Visible : Visibility.Collapsed;
    }
}

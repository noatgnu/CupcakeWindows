using Cupcake.Core.Browsing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Cupcake.App.Controls;

public sealed partial class BadgeView : UserControl
{
    public static readonly DependencyProperty BadgeProperty = DependencyProperty.Register(
        nameof(Badge), typeof(Badge), typeof(BadgeView), new PropertyMetadata(null, (view, _) => ((BadgeView)view).Update()));

    public BadgeView()
    {
        InitializeComponent();
        Loaded += (_, _) => Update();
    }

    public Badge? Badge
    {
        get => (Badge?)GetValue(BadgeProperty);
        set => SetValue(BadgeProperty, value);
    }

    private void Update()
    {
        Label.Text = Badge?.Text ?? "";
        VisualStateManager.GoToState(this, (Badge?.Tone ?? BadgeTone.Neutral).ToString(), useTransitions: false);
    }
}

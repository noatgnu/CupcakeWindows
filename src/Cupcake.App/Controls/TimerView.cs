using Cupcake.Core.Browsing;
using Cupcake.Core.Browsing.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Cupcake.App.Controls;

public sealed partial class TimerView : UserControl
{
    public static readonly DependencyProperty TimerProperty = DependencyProperty.Register(
        nameof(Timer), typeof(StepTimer), typeof(TimerView), new PropertyMetadata(null, (view, _) => ((TimerView)view).Update()));

    private readonly DispatcherTimer ticks = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly TextBlock label = new();

    public TimerView()
    {
        IsTabStop = false;
        Content = label;
        Visibility = Visibility.Collapsed;
        AutomationProperties.SetAutomationId(label, "StepTimer");
        ticks.Tick += (_, _) => Update();
        Loaded += (_, _) => Update();
        Unloaded += (_, _) => ticks.Stop();
    }

    public StepTimer? Timer
    {
        get => (StepTimer?)GetValue(TimerProperty);
        set => SetValue(TimerProperty, value);
    }

    private void Update()
    {
        Visibility = Timer is null ? Visibility.Collapsed : Visibility.Visible;
        if (Timer is not { } timer)
        {
            ticks.Stop();
            return;
        }

        var remaining = timer.RemainingAt(DateTimeOffset.UtcNow);
        label.Text = remaining == 0 ? "Timer finished"
            : timer.IsRunning ? $"Timer running, {Durations.Clock(remaining)} left"
            : $"Timer stopped, {Durations.Clock(remaining)} left";
        if (timer.IsRunning && remaining > 0 && IsLoaded)
        {
            ticks.Start();
        }
        else
        {
            ticks.Stop();
        }
    }
}

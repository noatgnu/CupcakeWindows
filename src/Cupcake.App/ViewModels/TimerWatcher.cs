using CommunityToolkit.Mvvm.ComponentModel;
using Cupcake.Core.Browsing;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace Cupcake.App.ViewModels;

public sealed partial class TimerWatcher : ObservableObject, IDisposable
{
    private readonly BrowseSource source;
    private readonly DispatcherTimer ticks = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Reloader reloader;
    private readonly DateTimeOffset openedAt = DateTimeOffset.UtcNow;
    private readonly DispatcherQueue dispatcher = DispatcherQueue.GetForCurrentThread();
    private readonly HashSet<(Guid, DateTimeOffset)> announced = [];
    private IReadOnlyList<RunningTimer> running = [];

    public TimerWatcher(BrowseSource source)
    {
        this.source = source;
        reloader = new Reloader(LoadAsync);
        ticks.Tick += (_, _) => Announce();
        if (source.Sync is { } sync)
        {
            sync.Records.TimersRefreshed += OnTimersRefreshed;
        }

        reloader.Request();
    }

    public event Action? Finished;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    public partial string Message { get; private set; } = "";

    public bool HasMessage
    {
        get => Message.Length > 0;
        set
        {
            if (!value)
            {
                Message = "";
            }
        }
    }

    public void Reload() => reloader.Request();

    public void Dispose()
    {
        if (source.Sync is { } sync)
        {
            sync.Records.TimersRefreshed -= OnTimersRefreshed;
        }

        ticks.Stop();
        reloader.Dispose();
    }

    private void OnTimersRefreshed() => dispatcher.TryEnqueue(reloader.Request);

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        try
        {
            running = await RunningTimers.ListAsync(source, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();
        Announce();
        if (running.Any(timer => timer.FinishesAt > DateTimeOffset.UtcNow))
        {
            ticks.Start();
        }
        else
        {
            ticks.Stop();
        }
    }

    private void Announce()
    {
        var now = DateTimeOffset.UtcNow;
        var finished = running
            .Where(timer => timer.FinishesAt > openedAt && timer.FinishesAt <= now && announced.Add((timer.ClientId, timer.FinishesAt)))
            .ToList();
        if (finished.Count > 0)
        {
            Message = string.Join('\n', finished.Select(timer => timer.Label));
            Finished?.Invoke();
        }

        if (running.All(timer => timer.FinishesAt <= now))
        {
            ticks.Stop();
        }
    }
}

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cupcake.Core.Auth;
using Cupcake.Core.Networking;
using Cupcake.Core.Sync;
using Microsoft.UI.Dispatching;
using Windows.Networking.Connectivity;

namespace Cupcake.App.ViewModels;

public sealed partial class SyncViewModel : ObservableObject, IDisposable
{
    private const string LocalFailure = "Cupcake couldn't finish syncing. Your changes are still on this computer.";
    private readonly AccountSession session;
    private readonly NotebookSync? sync;
    private readonly DispatcherQueue dispatcher = DispatcherQueue.GetForCurrentThread();
    private bool wasConnected = IsConnected();
    private int running;

    public SyncViewModel(AccountSession session)
    {
        this.session = session;
        sync = session.Sync;
        if (sync is not null)
        {
            sync.ProgressChanged += OnProgressChanged;
            sync.Notifications.UnreadCountChanged += OnUnreadCountChanged;
            NetworkInformation.NetworkStatusChanged += OnNetworkStatusChanged;
        }
    }

    public event Action? Edited;

    public bool IsAvailable => sync is not null;

    public bool WorksOffline
    {
        get => session.Client is { ForceOffline: true };
        set
        {
            if (value == WorksOffline)
            {
                return;
            }

            ErrorMessage = "";
            try
            {
                session.SetWorkOffline(value);
            }
            catch (AccountStorageException exception)
            {
                ErrorMessage = exception.Message;
            }

            OnPropertyChanged();
            OnPropertyChanged(nameof(CanSync));
            SyncNowCommand.NotifyCanExecuteChanged();
            if (CanSync)
            {
                SyncNowCommand.Execute(null);
            }
        }
    }

    public bool CanSync => sync is not null && !WorksOffline && !IsSyncing;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSync))]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    [NotifyCanExecuteChangedFor(nameof(SyncNowCommand))]
    public partial bool IsSyncing { get; private set; }

    public bool IsIdle => !IsSyncing;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProgress))]
    public partial string Progress { get; private set; } = "";

    public bool HasProgress => Progress.Length > 0;

    [ObservableProperty]
    public partial string LastSynced { get; private set; } = "Not synced yet since Cupcake opened.";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string ErrorMessage { get; private set; } = "";

    public bool HasError => ErrorMessage.Length > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasChanges))]
    [NotifyPropertyChangedFor(nameof(HasNoChanges))]
    [NotifyPropertyChangedFor(nameof(AttentionCount))]
    public partial IReadOnlyList<PendingChangeViewModel> Changes { get; private set; } = [];

    public bool HasChanges => Changes.Count > 0;

    public bool HasNoChanges => !HasChanges;

    [ObservableProperty]
    public partial int UnreadNotifications { get; private set; }

    public int AttentionCount => Changes.Count(change => change.NeedsAttention);

    public void Dispose()
    {
        if (sync is not null)
        {
            sync.ProgressChanged -= OnProgressChanged;
            sync.Notifications.UnreadCountChanged -= OnUnreadCountChanged;
            NetworkInformation.NetworkStatusChanged -= OnNetworkStatusChanged;
        }
    }

    [RelayCommand(CanExecute = nameof(CanSync))]
    public Task SyncNowAsync() => RunAsync(async active =>
    {
        await active.SyncAllAsync();
        LastSynced = $"Last synced at {DateTime.Now.ToString("t", CultureInfo.CurrentCulture)}.";
    });

    public Task ShowChangesAsync() => RunAsync(_ => Task.CompletedTask);

    public Task ReplayAsync()
    {
        Edited?.Invoke();
        return RunAsync(SendAsync);
    }

    [RelayCommand]
    public Task RetryAllAsync() => RunAsync(async active =>
    {
        foreach (var change in Changes.Where(change => change.CanRetry))
        {
            await active.Changes.RetryAsync(change.Id);
        }

        await SendAsync(active);
    });

    public Task RetryAsync(PendingChangeViewModel change) => RunAsync(async active =>
    {
        await active.Changes.RetryAsync(change.Id);
        await SendAsync(active);
    });

    public Task DiscardAsync(PendingChangeViewModel change) => RunAsync(active => active.Changes.DiscardAsync(change.Id));

    public Task KeepMineAsync(PendingChangeViewModel change) => RunAsync(async active =>
    {
        await active.Changes.KeepMineAsync(change.Id);
        await SendAsync(active);
    });

    public Task UseServerAsync(PendingChangeViewModel change) => RunAsync(active => active.UseServerAsync(change.Id));

    private static bool IsConnected() => NetworkInformation.GetInternetConnectionProfile() is not null;

    private Task SendAsync(NotebookSync active) => WorksOffline ? Task.CompletedTask : active.ReplayOutboxAsync();

    private async Task RunAsync(Func<NotebookSync, Task> work)
    {
        if (sync is null)
        {
            return;
        }

        running++;
        IsSyncing = true;
        ErrorMessage = "";
        try
        {
            await work(sync);
        }
        catch (OperationCanceledException)
        {
        }
        catch (ApiException exception)
        {
            ErrorMessage = exception.UserFacingMessage;
        }
        catch (Exception)
        {
            ErrorMessage = LocalFailure;
        }

        await LoadChangesAsync(sync);
        running--;
        IsSyncing = running > 0;
    }

    private async Task LoadChangesAsync(NotebookSync active)
    {
        if (session.Sync != active || session.Notebook is not { } notebook)
        {
            return;
        }

        var known = Changes.ToDictionary(change => change.Id, change => change.Comparison);
        try
        {
            Changes = await Task.Run(async () =>
            {
                using var context = notebook.CreateContext();
                var changes = new List<PendingChangeViewModel>();
                foreach (var entry in await active.Changes.ListAsync())
                {
                    changes.Add(new PendingChangeViewModel(entry, await context.TitleAsync(entry)) { Comparison = known.GetValueOrDefault(entry.Id) });
                }

                return changes;
            });
        }
        catch (Exception)
        {
            ErrorMessage = "Cupcake couldn't read the changes waiting in this notebook.";
            return;
        }

        if (Changes.Any(change => change.IsConflict))
        {
            _ = CompareAsync(active);
        }
    }

    private async Task CompareAsync(NotebookSync active)
    {
        try
        {
            var isOnline = !WorksOffline;
            var compared = await Task.Run(() => active.CompareConflictsAsync(isOnline));
            foreach (var change in Changes)
            {
                change.Comparison = compared.GetValueOrDefault(change.Id);
            }
        }
        catch (Exception)
        {
        }
    }

    private void OnProgressChanged(SyncProgress? progress) => dispatcher.TryEnqueue(() => Progress = progress?.Label ?? "");

    private void OnUnreadCountChanged() => dispatcher.TryEnqueue(() => UnreadNotifications = sync?.Notifications.UnreadCount ?? 0);

    private void OnNetworkStatusChanged(object sender) => dispatcher.TryEnqueue(() =>
    {
        var connected = IsConnected();
        var returned = connected && !wasConnected;
        wasConnected = connected;
        if (returned)
        {
            _ = ReplayAsync();
        }
    });
}

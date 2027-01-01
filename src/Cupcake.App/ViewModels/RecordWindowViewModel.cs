using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Cupcake.App.Services;
using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;

namespace Cupcake.App.ViewModels;

public sealed partial class RecordWindowViewModel : ObservableObject, IDisposable
{
    private readonly BrowseSource source;
    private readonly SyncViewModel sync;
    private readonly IAppNavigator navigator;
    private readonly Stack<DetailViewModel> history = new();

    public RecordWindowViewModel(BrowseSource source, SyncViewModel sync, IAppNavigator navigator, RecordLink link)
    {
        this.source = source;
        this.sync = sync;
        this.navigator = navigator;
        Editor = new RecordEditor(source);
        Detail = Create(link);
        sync.PropertyChanged += OnSyncChanged;
        sync.Edited += Reload;
    }

    public event Action? Finished;

    public RecordEditor Editor { get; }

    [ObservableProperty]
    public partial DetailViewModel Detail { get; private set; }

    public bool CanGoBack => history.Count > 0;

    public DetailViewModel CreateDetail(RecordLink link) => new(source, link);

    public void OpenLink(RecordLink link)
    {
        if (link.OnlyHasOwnWindow)
        {
            navigator.ShowRecord(link);
            return;
        }

        history.Push(Detail);
        Detail = Create(link);
        OnPropertyChanged(nameof(CanGoBack));
    }

    public void GoBack()
    {
        if (!history.TryPop(out var previous))
        {
            Finished?.Invoke();
            return;
        }

        Detail.Dispose();
        Detail = previous;
        OnPropertyChanged(nameof(CanGoBack));
        previous.Reload();
    }

    public async Task FinishEditAsync(EditResult result, DetailViewModel edited)
    {
        await edited.FinishAsync(result);
        if (result.ClosesRecord && edited == Detail)
        {
            GoBack();
        }

        if (result.Opens is { } link)
        {
            OpenLink(link);
        }

        if (result.OpensWindow is { } window)
        {
            navigator.ShowSdrfDocuments(window);
        }

        if (result.Refreshes)
        {
            await edited.RefreshCommand.ExecuteAsync(null);
        }

        await sync.ReplayAsync();
    }

    public void Dispose()
    {
        sync.PropertyChanged -= OnSyncChanged;
        sync.Edited -= Reload;
        Detail.Dispose();
        while (history.TryPop(out var closed))
        {
            closed.Dispose();
        }
    }

    private DetailViewModel Create(RecordLink link)
    {
        var opened = CreateDetail(link);
        opened.Saved += sync.ReplayAsync;
        _ = opened.OpenAsync();
        return opened;
    }

    private void Reload() => Detail.Reload();

    private void OnSyncChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SyncViewModel.Progress) or nameof(SyncViewModel.IsSyncing))
        {
            Reload();
        }
    }
}

using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cupcake.App.Services;
using Cupcake.Core.Browsing;
using Cupcake.Core.Browsing.Records;
using Cupcake.Core.Editing;
using Cupcake.Core.Networking;

namespace Cupcake.App.ViewModels;

public sealed partial class BrowseViewModel : ObservableObject, IDisposable
{
    private const string Unreachable = "The server can't be reached right now.";
    private readonly BrowseSource source;
    private readonly SyncViewModel sync;
    private readonly IAppNavigator navigator;
    private readonly IReadOnlyList<RecordBrowser> browsers;
    private readonly Stack<DetailViewModel> history = new();
    private readonly Reloader reloader;
    private long? location;
    private bool refetches;
    private RowList<EditOption> localEdits = [];
    private bool isMerging;
    private string? selectedId;

    public BrowseViewModel(string title, BrowseSource source, SyncViewModel sync, IAppNavigator navigator, params IReadOnlyList<RecordBrowser> browsers)
    {
        Title = title;
        this.source = source;
        this.sync = sync;
        this.navigator = navigator;
        this.browsers = browsers;
        Editor = new RecordEditor(source);
        reloader = new Reloader(LoadAsync);
        ShowFilters();
        sync.PropertyChanged += OnSyncChanged;
        sync.Edited += Reload;
    }

    public string Title { get; }

    public IReadOnlyList<string> Views => [.. browsers.Select(browser => browser.Name)];

    public bool HasServer => source.Sync is not null;

    public bool HasViews => browsers.Count > 1;

    public int SelectedView
    {
        get;
        set
        {
            if (value < 0 || !SetProperty(ref field, value))
            {
                return;
            }

            location = null;
            localEdits = [];
            Search = "";
            IsToggled = false;
            CloseDetail();
            ShowFilters();
            OnPropertyChanged(nameof(SearchHint));
            OnPropertyChanged(nameof(Edits));
            _ = reloader.RestartAsync();
        }
    }

    public event Action? Moving;

    public IReadOnlyList<EditOption> Edits => [.. Browser.Edits, .. localEdits];

    public RecordEditor Editor { get; }

    public string SearchHint => Browser.SearchHint;

    public string Search
    {
        get;
        set => Change(ref field, value);
    } = "";

    public bool IsToggled
    {
        get;
        set => Change(ref field, value);
    }

    [ObservableProperty]
    public partial IReadOnlyList<ChoiceViewModel> Filters { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasToggle))]
    public partial string ToggleLabel { get; private set; } = "";

    public bool HasToggle => ToggleLabel.Length > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCrumbs))]
    public partial IReadOnlyList<Crumb> Crumbs { get; private set; } = [];

    public bool HasCrumbs => Crumbs.Count > 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    public partial string Notice { get; private set; } = "";

    public bool HasNotice => Notice.Length > 0;

    [ObservableProperty]
    public partial bool IsEmpty { get; private set; }

    [ObservableProperty]
    public partial string EmptyTitle { get; private set; } = "";

    [ObservableProperty]
    public partial string EmptyMessage { get; private set; } = "";

    [ObservableProperty]
    public partial bool HasUnread { get; private set; }

    public ObservableCollection<BrowseRow> Rows { get; } = [];

    public BrowseRow? SelectedRow
    {
        get;
        set
        {
            if (!SetProperty(ref field, value) || isMerging || value is null)
            {
                return;
            }

            _ = SelectAsync(value);
        }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDetail))]
    [NotifyPropertyChangedFor(nameof(HasHistory))]
    [NotifyPropertyChangedFor(nameof(ShowsList))]
    [NotifyPropertyChangedFor(nameof(ShowsDetail))]
    [NotifyPropertyChangedFor(nameof(CanGoBack))]
    [NotifyPropertyChangedFor(nameof(ShowsHint))]
    public partial DetailViewModel? Detail { get; private set; }

    public bool HasDetail => Detail is not null;

    public bool HasHistory => history.Count > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsList))]
    [NotifyPropertyChangedFor(nameof(ShowsDetail))]
    [NotifyPropertyChangedFor(nameof(CanGoBack))]
    [NotifyPropertyChangedFor(nameof(ShowsHint))]
    public partial bool IsNarrow { get; set; }

    public bool ShowsList => !IsNarrow || !HasDetail;

    public bool ShowsDetail => HasDetail;

    public bool ShowsHint => !IsNarrow && !HasDetail;

    public bool CanGoBack => HasHistory || (IsNarrow && HasDetail);

    private RecordBrowser Browser => browsers[SelectedView];

    public Task OpenAsync() => reloader.RestartAsync();

    public DetailViewModel CreateDetail(RecordLink link) => new(source, link);

    public void OpenLink(RecordLink link)
    {
        if (link.OnlyHasOwnWindow)
        {
            OpenWindow(link);
            return;
        }

        if (Detail is { } current)
        {
            history.Push(current);
        }

        ShowDetail(link);
    }

    public void OpenWindow(RecordLink link) => navigator.ShowRecord(link);

    public void OpenLocation(Crumb crumb) => MoveTo(crumb.Location);

    [RelayCommand]
    public void GoBack()
    {
        if (history.TryPop(out var previous))
        {
            Detail?.Dispose();
            Detail = previous;
            previous.Reload();
        }
        else
        {
            CloseDetail();
        }
    }

    public async Task FinishEditAsync(EditResult result, DetailViewModel? edited)
    {
        if (edited is not null)
        {
            await edited.FinishAsync(result);
        }

        if (result.ClosesRecord && edited is not null && edited == Detail)
        {
            GoBack();
        }

        if (result.Opens is { } link)
        {
            if (edited is null)
            {
                CloseDetail();
                selectedId = link switch
                {
                    RecordLink.Session(var id) => id.ToString(),
                    RecordLink.Protocol(var id) => id.ToString(),
                    RecordLink.StoredReagent(var id) => id.ToString(),
                    RecordLink.Job(var id) => id.ToString(),
                    RecordLink.Project(var id) => id.ToString(),
                    RecordLink.Instrument(var id) => InstrumentBrowser.RowId(id),
                    _ => null,
                };
            }

            OpenLink(link);
        }

        if (result.OpensWindow is { } window)
        {
            navigator.ShowSdrfDocuments(window);
        }

        reloader.Request();
        if (result.Refreshes && edited is not null)
        {
            await edited.RefreshCommand.ExecuteAsync(null);
        }

        Detail?.Reload();
        await sync.ReplayAsync();
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        refetches = true;
        var listing = reloader.RestartAsync();
        if (!Browser.ReadsFromServer && sync.CanSync)
        {
            await sync.SyncNowAsync();
        }

        await listing;
    }

    [RelayCommand]
    public async Task MarkAllReadAsync()
    {
        if (Browser is NotificationBrowser notifications)
        {
            await ReportAsync(() => notifications.MarkAllReadAsync());
            await reloader.RestartAsync();
        }
    }

    public void Dispose()
    {
        sync.PropertyChanged -= OnSyncChanged;
        sync.Edited -= Reload;
        reloader.Dispose();
        CloseDetail();
    }

    private void Change<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (SetProperty(ref field, value, name))
        {
            _ = reloader.RestartAsync();
        }
    }

    private void ShowFilters() => Filters =
    [
        .. Browser.Filters.Select(filter => new ChoiceViewModel(
            new DetailChoice(filter.Name, filter.Name, filter.Options, 0), "", _ => reloader.RestartAsync())),
    ];

    private async Task SelectAsync(BrowseRow row)
    {
        if (row.Link is RecordLink.Location(var place))
        {
            MoveTo(place);
            return;
        }

        CloseHistory();
        selectedId = row.Id;
        if (row.Link is { } link)
        {
            Detail?.Dispose();
            ShowDetail(link);
        }
        else
        {
            CloseDetail(keepsSelection: true);
        }

        if (row.IsUnread && Browser is var browser)
        {
            await ReportAsync(() => browser.OpenedAsync(row));
            reloader.Request();
        }
    }

    private void MoveTo(long? place)
    {
        Moving?.Invoke();
        CloseDetail();
        location = place;
        _ = reloader.RestartAsync();
    }

    private void ShowDetail(RecordLink link)
    {
        var opened = CreateDetail(link);
        opened.Saved += sync.ReplayAsync;
        Detail = opened;
        _ = opened.OpenAsync();
    }

    private void CloseDetail(bool keepsSelection = false)
    {
        CloseHistory();
        Detail?.Dispose();
        Detail = null;
        if (!keepsSelection)
        {
            selectedId = null;
            SelectedRow = null;
        }
    }

    private void CloseHistory()
    {
        while (history.TryPop(out var closed))
        {
            closed.Dispose();
        }
    }

    private async Task ReportAsync(Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (OperationCanceledException)
        {
        }
        catch (ApiException exception)
        {
            Notice = exception.UserFacingMessage;
        }
    }

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        var refetching = refetches;
        BrowseResult result;
        try
        {
            result = await Browser.ListAsync(
                new BrowseQuery
                {
                    Search = Search,
                    Filters = [.. Filters.Select(filter => filter.Selected)],
                    IsToggled = IsToggled,
                    Location = location,
                    Refetches = refetching,
                },
                cancellationToken);
        }
        catch (ApiTransportException)
        {
            Fail(Unreachable);
            return;
        }
        catch (ApiException exception)
        {
            Fail(exception.UserFacingMessage);
            return;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Fail("Cupcake couldn't read this notebook.");
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();
        refetches = false;
        isMerging = true;
        Rows.ReplaceWith(result.Rows);
        SelectedRow = Rows.FirstOrDefault(row => row.Id == selectedId);
        isMerging = false;
        Notice = result.Notice;
        if (!result.Edits.Equals(localEdits))
        {
            localEdits = result.Edits;
            OnPropertyChanged(nameof(Edits));
        }

        ToggleLabel = result.ToggleLabel;
        if (!result.Crumbs.SequenceEqual(Crumbs))
        {
            Crumbs = [.. result.Crumbs];
        }

        EmptyTitle = Search.Trim().Length > 0 ? "No Matches" : result.EmptyTitle;
        EmptyMessage = Search.Trim().Length > 0 ? "" : result.EmptyMessage;
        IsEmpty = Rows.Count == 0;
        HasUnread = Browser is NotificationBrowser { HasUnread: true };
    }

    private void Fail(string message)
    {
        refetches = false;
        Notice = message;
        EmptyTitle = "";
        EmptyMessage = "";
    }

    private void OnSyncChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SyncViewModel.Progress) or nameof(SyncViewModel.IsSyncing))
        {
            Reload();
        }
    }

    private void Reload()
    {
        reloader.Request();
        Detail?.Reload();
    }
}

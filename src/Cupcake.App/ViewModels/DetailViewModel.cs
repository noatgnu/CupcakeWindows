using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Cupcake.Core.Networking;
using Cupcake.Core.Sync;
using Microsoft.UI.Dispatching;

namespace Cupcake.App.ViewModels;

public sealed partial class DetailViewModel : ObservableObject, IDisposable
{
    private const string SavedCopy = "The server can't be reached, so this shows what's saved on this computer.";
    private readonly BrowseSource? source;
    private readonly RecordPage page;
    private readonly NoteFileLoader? files;
    private readonly Reloader reloader;
    private readonly CancellationTokenSource closing = new();
    private readonly DetailChoices selected = [];
    private RowList<DetailChoice> offered = [];
    private int refreshing;
    private bool hasResumed;
    private readonly DispatcherQueue dispatcher = DispatcherQueue.GetForCurrentThread();
    private readonly Queue<LiveEvent> arrived = [];
    private IReadOnlyList<IDisposable> subscriptions = [];
    private bool isFollowing;

    public DetailViewModel(BrowseSource source, RecordLink link)
        : this(RecordPage.For(source, link), new SheetEditor(source))
    {
        this.source = source;
        Window = link is RecordLink.Protocol or RecordLink.Job or RecordLink.Session ? link : null;
        files = new NoteFileLoader(source);
    }

    public DetailViewModel(RecordPage page, SheetEditor? editor = null)
    {
        this.page = page;
        reloader = new Reloader(LoadAsync);
        Sheet = new SheetViewModel(editor, SheetSavedAsync);
    }

    [ObservableProperty]
    public partial string Title { get; private set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<Badge> Badges { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<EditOption> Edits { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<ChoiceViewModel> Choices { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSearch))]
    public partial string SearchHint { get; private set; } = "";

    public bool HasSearch => SearchHint.Length > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    public partial string Notice { get; private set; } = "";

    public bool HasNotice => Notice.Length > 0;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand))]
    public partial bool IsRefreshing { get; private set; }

    public bool CanRefresh => source is { IsConnected: true } && !IsRefreshing;

    public bool HasServer => source?.Sync is not null;

    public RecordLink? Window { get; }

    public SheetViewModel Sheet { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsItems))]
    public partial bool ShowsGrid { get; private set; }

    public bool ShowsItems => !ShowsGrid;

    public event Func<Task>? Saved;

    public string Search
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
            {
                selected.Search = value;
                _ = reloader.RestartAsync();
            }
        }
    } = "";

    public Action<int>? ResumesAt { get; set; }

    public ObservableCollection<object> Items { get; } = [];

    public async Task OpenAsync()
    {
        if (page.Documents is { } documents)
        {
            documents.Changed += OnStoreChanged;
        }

        if (page.Reference is { } reference)
        {
            reference.Changed += OnStoreChanged;
        }

        if (page.Favourites is { } favourites)
        {
            favourites.Changed += OnStoreChanged;
        }

        if (source?.Sync is { } sync)
        {
            subscriptions = [.. page.Topics.Select(topic => sync.Live.Subscribe(topic, change => dispatcher.TryEnqueue(() => Follow(change))))];
        }

        await reloader.RestartAsync();
        await RefreshAsync(includesNotes: false);
    }

    public async Task FinishAsync(EditResult result)
    {
        if (result.Changed is { } changed)
        {
            Sheet.Record(changed);
        }

        if (result.ToApply is { } edit)
        {
            await Sheet.ApplyAsync(edit);
        }
    }

    public void Reload() => reloader.Request();

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private Task RefreshAsync() => RefreshAsync(includesNotes: true);

    public void Dispose()
    {
        if (page.Documents is { } documents)
        {
            documents.Changed -= OnStoreChanged;
        }

        if (page.Reference is { } reference)
        {
            reference.Changed -= OnStoreChanged;
        }

        if (page.Favourites is { } favourites)
        {
            favourites.Changed -= OnStoreChanged;
        }

        foreach (var subscription in subscriptions)
        {
            subscription.Dispose();
        }

        closing.Cancel();
        reloader.Dispose();
    }

    private void OnStoreChanged() => dispatcher.TryEnqueue(Reload);

    private async void Follow(LiveEvent change)
    {
        arrived.Enqueue(change);
        if (isFollowing)
        {
            return;
        }

        isFollowing = true;
        while (arrived.TryDequeue(out var next) && !closing.IsCancellationRequested)
        {
            try
            {
                if (await page.FollowAsync(next, closing.Token))
                {
                    reloader.Request();
                }
            }
            catch (Exception exception) when (exception is ApiException or OperationCanceledException)
            {
            }
            catch (Exception)
            {
                Notice = "Cupcake couldn't save the latest details. This shows what was saved before.";
            }
        }

        isFollowing = false;
    }

    private async Task RefreshAsync(bool includesNotes)
    {
        if (source is not { IsConnected: true } || closing.IsCancellationRequested)
        {
            return;
        }

        refreshing++;
        IsRefreshing = true;
        Notice = "";
        try
        {
            await page.RefreshAsync(selected, includesNotes, closing.Token);
        }
        catch (OperationCanceledException)
        {
        }
        catch (ApiTransportException)
        {
            Notice = SavedCopy;
        }
        catch (ApiException exception)
        {
            Notice = exception.UserFacingMessage;
        }
        catch (Exception)
        {
            Notice = "Cupcake couldn't save the latest details. This shows what was saved before.";
        }

        refreshing--;
        IsRefreshing = refreshing > 0;
        reloader.Request();
    }

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        DetailPage? loaded;
        try
        {
            loaded = await page.LoadAsync(selected, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Notice = "Cupcake couldn't read this from the notebook.";
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (loaded is null)
        {
            Title = "Not on this computer";
            SearchHint = "";
            Badges = [];
            Edits = [];
            Choices = [];
            offered = [];
            Sheet.Show(null);
            ShowsGrid = false;
            Items.ReplaceWith([new DetailEmpty("This record isn't in this notebook. It may appear after the next sync.")]);
            return;
        }

        Title = loaded.Title;
        SearchHint = loaded.SearchHint;
        if (!loaded.Badges.SequenceEqual(Badges))
        {
            Badges = [.. loaded.Badges];
        }

        if (!loaded.Edits.SequenceEqual(Edits))
        {
            Edits = [.. loaded.Edits];
        }

        Offer(loaded.Choices);
        Sheet.Show(loaded.Sheet);
        ShowsGrid = loaded.ShowsGrid;
        Items.ReplaceWith([.. loaded.Sections.SelectMany(Flatten)]);
        Resume();
    }

    private void Resume()
    {
        if (hasResumed)
        {
            return;
        }

        hasResumed = true;
        var first = Items.OfType<StepItem>().FirstOrDefault();
        for (var index = 0; index < Items.Count; index++)
        {
            if (Items[index] is StepItem { IsLastViewed: true } step && step != first)
            {
                ResumesAt?.Invoke(index);
                return;
            }
        }
    }

    private void Offer(RowList<DetailChoice> choices)
    {
        if (choices.Select(Shape).SequenceEqual(offered.Select(Shape)))
        {
            return;
        }

        offered = choices;
        Choices = [.. choices.Select(choice => new ChoiceViewModel(choice.Key, choice.Label, choice.Options, choice.Selected, Choose))];

        static (string, RowList<string>) Shape(DetailChoice choice) => (choice.Key, choice.Options);
    }

    private async void Choose()
    {
        foreach (var choice in Choices)
        {
            selected[choice.Key] = choice.Selected;
        }

        page.Remember(selected);
        await reloader.RestartAsync();
        await RefreshAsync(includesNotes: false);
    }

    private async Task SheetSavedAsync()
    {
        await reloader.RestartAsync();
        if (Saved is { } saved)
        {
            await saved();
        }
    }

    private IEnumerable<object> Flatten(DetailSection section) =>
    [
        new DetailHeader(section.Title) { Edits = section.Edits },
        .. section.Items.Count == 0
            ? [new DetailEmpty(section.EmptyMessage)]
            : section.Items.Select(item => item is NoteItem note ? (object)new NoteEntry(note, files!) : item),
    ];
}

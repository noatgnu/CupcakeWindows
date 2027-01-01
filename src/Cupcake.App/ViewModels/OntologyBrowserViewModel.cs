using CommunityToolkit.Mvvm.ComponentModel;
using Cupcake.Core.Editing;
using Cupcake.Core.Metadata;
using Cupcake.Core.Reference;
using Cupcake.Core.Sync;

namespace Cupcake.App.ViewModels;

public sealed partial class OntologyBrowserViewModel : ObservableObject, IDisposable
{
    private static readonly TimeSpan TypingPause = TimeSpan.FromMilliseconds(300);
    private readonly OntologyBrowser browser;
    private readonly Reloader reloader;

    public OntologyBrowserViewModel(OntologyBrowser browser)
    {
        this.browser = browser;
        reloader = new Reloader(SearchAsync);
    }

    public bool CanSearchOnline => browser.CanSearchOnline;

    public string Search
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
            {
                _ = reloader.RestartAsync();
            }
        }
    } = "";

    public int Mode
    {
        get;
        set
        {
            if (value >= 0 && SetProperty(ref field, value))
            {
                _ = ShowDatabasesAsync();
                _ = reloader.RestartAsync();
            }
        }
    }

    public int Match
    {
        get;
        set
        {
            if (value >= 0 && SetProperty(ref field, value))
            {
                _ = reloader.RestartAsync();
            }
        }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial IReadOnlyList<OntologyResults> Groups { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<OntologyDatabaseViewModel> Databases { get; private set; } = [];

    [ObservableProperty]
    public partial string EmptyTitle { get; private set; } = "Search Ontology Terms";

    [ObservableProperty]
    public partial string EmptyMessage { get; private set; } = TooShort;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial string ErrorMessage { get; private set; } = "";

    public bool HasError => ErrorMessage.Length > 0;

    public bool IsEmpty => Groups.Count == 0 && !HasError;

    private static string TooShort => "Type at least 2 characters to search across enabled databases.";

    private bool IsOnline => Mode == 1;

    public async Task ShowDatabasesAsync()
    {
        try
        {
            Databases = [.. (await browser.DatabasesAsync(IsOnline)).Select(database => new OntologyDatabaseViewModel(database, ChooseDatabases))];
        }
        catch (SyncException exception)
        {
            ErrorMessage = exception.Message;
        }
    }

    public void Dispose() => reloader.Dispose();

    private void ChooseDatabases()
    {
        browser.Choose(IsOnline, Databases.Where(database => database.IsChosen).Select(database => database.Key));
        _ = reloader.RestartAsync();
    }

    private async Task SearchAsync(CancellationToken cancellationToken)
    {
        var text = Search.Trim();
        if (text.Length >= OntologySearch.MinimumLength)
        {
            await Task.Delay(TypingPause, cancellationToken);
        }

        IReadOnlyList<OntologyGroup> found = [];
        var problem = "";
        try
        {
            found = await browser.SearchAsync(text, IsOnline, Match == 1 ? OntologyMatch.StartsWith : OntologyMatch.Contains, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            problem = Problems.Describe(exception);
        }

        cancellationToken.ThrowIfCancellationRequested();
        (EmptyTitle, EmptyMessage) = text.Length < OntologySearch.MinimumLength
            ? ("Search Ontology Terms", TooShort)
            : ("No Results", "No matches in the currently enabled databases.");
        ErrorMessage = problem;
        Groups = [.. found.Select(group => new OntologyResults(group.Title, [.. group.Terms.Select(term => new OntologyResult(term))]))];
    }
}

public sealed record OntologyResults(string Title, IReadOnlyList<OntologyResult> Terms);

public sealed record OntologyResult(OntologyTerm Term)
{
    public string Title => Term.Title;

    public string Badge { get; } = OntologyTermText.BadgeOf(Term);

    public string Summary { get; } = OntologyTermText.SummaryOf(Term);
}

public sealed class OntologyDatabaseViewModel(OntologyDatabase database, Action changed)
{
    public string Key => database.Key;

    public string Name => database.Name;

    public bool IsAvailable => database.IsAvailable;

    public bool? Checked
    {
        get => IsChosen;
        set
        {
            if (value is { } chosen && chosen != IsChosen)
            {
                IsChosen = chosen;
                changed();
            }
        }
    }

    public bool IsChosen { get; private set; } = database is { IsChosen: true, IsAvailable: true };
}

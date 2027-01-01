using Cupcake.App.ViewModels;
using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Cupcake.Core.Networking;
using Cupcake.Core.Sync;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace Cupcake.App.Controls;

public sealed partial class FavouritesPanel : UserControl
{
    private const int FilteredCount = 5;
    private const double ListHeight = 160;
    private static readonly string[] Scopes = ["Personal", "Lab Group", "Global"];
    private readonly FavouritesField field;
    private readonly Func<Task<string>> readValue;
    private readonly Action<RowList<FormOption>> fill;
    private readonly Reloader reloader;
    private readonly ComboBox scope = new() { ItemsSource = Scopes, SelectedIndex = 0 };
    private readonly ComboBox groups = new() { Header = "Lab Group", Visibility = Visibility.Collapsed };
    private readonly TextBox filter = new() { PlaceholderText = "Filter", Visibility = Visibility.Collapsed };
    private readonly ListView list = new() { MaxHeight = ListHeight, SelectionMode = ListViewSelectionMode.None, IsItemClickEnabled = true };
    private readonly TextBlock empty = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBox displayName = new() { Header = "Display name (optional)" };
    private readonly Button add = new();
    private readonly TextBlock result = new() { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
    private IReadOnlyList<Favourite> favourites = [];
    private bool isAdding;

    public FavouritesPanel(
        FavouritesField field, Func<Task<string>> readValue, Action<RowList<FormOption>> fill, Action<RecordLink>? openLink)
    {
        this.field = field;
        this.readValue = readValue;
        this.fill = fill;
        reloader = new Reloader(LoadAsync);
        IsTabStop = false;
        scope.Header = field.Label;
        Identify(scope, "FavouriteScope");
        Identify(groups, "FavouriteGroup");
        Identify(filter, "FavouriteFilter");
        Identify(list, "FavouriteList");
        Identify(displayName, "FavouriteDisplayName");
        Identify(add, "AddFavourite");
        Identify(result, "FavouriteResult");
        AutomationProperties.SetName(filter, "Filter favourites");
        AutomationProperties.SetName(list, field.Label);
        AutomationProperties.SetLiveSetting(result, AutomationLiveSetting.Polite);
        var manage = new Button { Content = "Manage My Favourites…", Visibility = openLink is null ? Visibility.Collapsed : Visibility.Visible };
        Identify(manage, "ManageFavourites");
        manage.Click += (_, _) => openLink?.Invoke(new RecordLink.Favourites());
        scope.SelectionChanged += (_, _) =>
        {
            filter.Text = "";
            Say("");
            _ = reloader.RestartAsync();
        };
        groups.SelectionChanged += (_, _) => _ = reloader.RestartAsync();
        filter.TextChanged += (_, _) => Show();
        list.ItemClick += (_, click) => Pick((Favourite)click.ClickedItem);
        add.Click += async (_, _) => await AddAsync();
        Content = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                scope, groups, filter, list, empty, displayName,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { add, manage } },
                result,
            },
        };
        Show();
        Loaded += async (_, _) => await OpenAsync();
        Unloaded += (_, _) =>
        {
            if (!IsLoaded)
            {
                field.Favourites.Changed -= OnChanged;
            }
        };
    }

    private FavouriteScope Scope => (FavouriteScope)scope.SelectedIndex;

    private long? Group => (groups.SelectedItem as FavouriteGroup)?.ServerId;

    private static void Identify(FrameworkElement element, string id) => AutomationProperties.SetAutomationId(element, id);

    private async Task OpenAsync()
    {
        field.Favourites.Changed -= OnChanged;
        field.Favourites.Changed += OnChanged;
        try
        {
            groups.ItemsSource = await field.Favourites.GroupsAsync();
            groups.SelectedIndex = groups.Items.Count > 0 ? 0 : -1;
            await reloader.RestartAsync();
            await field.Favourites.RefreshAsync(field.ColumnName);
        }
        catch (ApiException)
        {
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception)
        {
            Say("Cupcake couldn't save the latest favourites. These were saved before.");
        }

        reloader.Request();
    }

    private void OnChanged() => DispatcherQueue.TryEnqueue(reloader.Request);

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        try
        {
            var loaded = await field.Favourites.ListAsync(Scope, Group, field.ColumnName, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            favourites = loaded;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Say("Cupcake couldn't read your favourites.");
        }

        Show();
    }

    private void Show()
    {
        var search = filter.Text.Trim();
        var shown = favourites.Where(favourite => favourite.Label.Contains(search, StringComparison.CurrentCultureIgnoreCase)).ToList();
        if (list.ItemsSource is not List<Favourite> current || !current.SequenceEqual(shown))
        {
            list.ItemsSource = shown;
        }

        list.Visibility = shown.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        empty.Text = favourites.Count == 0 ? "None yet" : $"No matches for “{search}”";
        empty.Visibility = shown.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
        filter.Visibility = favourites.Count > FilteredCount ? Visibility.Visible : Visibility.Collapsed;
        groups.Visibility = Scope == FavouriteScope.LabGroup && groups.Items.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        add.Content = $"Add Current Value to {Scopes[scope.SelectedIndex]}";
        add.IsEnabled = Scope != FavouriteScope.LabGroup || Group is not null;
    }

    private void Pick(Favourite favourite)
    {
        var fields = field.Fill(favourite.Value);
        if (fields.Count == 0)
        {
            Say($"“{favourite.Value}” doesn't fit the fields of this column.");
            return;
        }

        fill(fields);
        Say($"Filled in {favourite.Value}.");
    }

    private async Task AddAsync()
    {
        if (isAdding)
        {
            return;
        }

        isAdding = true;
        try
        {
            var value = await readValue();
            if (value.Length == 0)
            {
                Say("Enter a value first.");
            }
            else
            {
                var chosen = Scopes[scope.SelectedIndex];
                await field.AddAsync(Scope, Group, value, displayName.Text);
                displayName.Text = "";
                Say($"Added {value} to {chosen}.");
            }
        }
        catch (Exception exception)
        {
            Say(Problems.Describe(exception));
        }

        isAdding = false;
    }

    private void Say(string words)
    {
        result.Text = words;
        result.Visibility = words.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}

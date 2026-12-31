using System.Collections.ObjectModel;
using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Cupcake.Core.Sync;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Cupcake.App.Controls;

public sealed partial class PeoplePicker : UserControl
{
    private static readonly TimeSpan TypingPause = TimeSpan.FromMilliseconds(300);
    private readonly PeopleField field;
    private readonly Action<RowList<string>> changed;
    private readonly ObservableCollection<FormOption> people;
    private readonly StackPanel names = new() { Spacing = 4 };
    private readonly TextBlock problem = new() { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
    private CancellationTokenSource? searching;

    public PeoplePicker(PeopleField field, Action<RowList<string>> changed)
    {
        this.field = field;
        this.changed = changed;
        IsTabStop = false;
        people = [.. field.People];
        var search = new AutoSuggestBox
        {
            PlaceholderText = "Add someone by username", DisplayMemberPath = nameof(FormOption.Label), TextMemberPath = nameof(FormOption.Label),
        };
        AutomationProperties.SetName(search, $"Add to {field.Label}");
        AutomationProperties.SetAutomationId(search, $"{field.Key}Search");
        search.TextChanged += async (_, change) =>
        {
            if (change.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
            {
                await SearchAsync(search);
            }
        };
        search.QuerySubmitted += (_, query) =>
        {
            var person = query.ChosenSuggestion as FormOption
                ?? (search.ItemsSource as IReadOnlyList<FormOption>)?.FirstOrDefault(
                    option => option.Label.Equals(query.QueryText.Trim(), StringComparison.OrdinalIgnoreCase));
            if (person is not null)
            {
                Add(person);
                search.Text = "";
                search.ItemsSource = null;
            }
        };
        Content = new StackPanel { Spacing = 4, Children = { new TextBlock { Text = field.Label }, names, search, problem } };
        Unloaded += (_, _) => searching?.Cancel();
        ShowNames();
    }

    private async Task SearchAsync(AutoSuggestBox search)
    {
        searching?.Cancel();
        using var current = new CancellationTokenSource();
        searching = current;
        try
        {
            await Task.Delay(TypingPause, current.Token);
            var text = search.Text.Trim();
            var found = text.Length == 0 ? [] : await field.Search(text, current.Token);
            current.Token.ThrowIfCancellationRequested();
            search.ItemsSource = found.Where(option => people.All(person => person.Id != option.Id)).ToList();
            problem.Visibility = Visibility.Collapsed;
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            problem.Text = Problems.Describe(exception);
            problem.Visibility = Visibility.Visible;
        }
        finally
        {
            if (searching == current)
            {
                searching = null;
            }
        }
    }

    private void Add(FormOption person)
    {
        if (people.All(known => known.Id != person.Id))
        {
            people.Add(person);
            Update();
        }
    }

    private void Update()
    {
        ShowNames();
        changed([.. people.Select(person => person.Id)]);
    }

    private void ShowNames()
    {
        names.Children.Clear();
        if (people.Count == 0)
        {
            names.Children.Add(new TextBlock { Text = "Nobody yet.", Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"] });
        }

        foreach (var person in people)
        {
            var remove = new Button { Content = "Remove" };
            AutomationProperties.SetName(remove, $"Remove {person.Label}");
            remove.Click += (_, _) =>
            {
                people.Remove(person);
                Update();
            };
            names.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 8,
                Children = { remove, new TextBlock { Text = person.Label, VerticalAlignment = VerticalAlignment.Center } },
            });
        }
    }
}

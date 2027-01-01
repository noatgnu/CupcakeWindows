using Cupcake.Core.Editing;
using Cupcake.Core.Sync;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace Cupcake.App.Controls;

public sealed partial class SuggestBox : UserControl
{
    private const string ItemTemplateXaml = """
        <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
            <StackPanel Padding="0,6">
                <TextBlock Text="{Binding Label}" TextWrapping="Wrap" />
                <TextBlock Text="{Binding Detail}" FontSize="12" Opacity="0.75" TextWrapping="Wrap" />
            </StackPanel>
        </DataTemplate>
        """;

    private static readonly TimeSpan TypingPause = TimeSpan.FromMilliseconds(300);
    private readonly TextField text;
    private readonly AutoSuggestBox box;
    private readonly TextBlock message = new() { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
    private readonly ComboBox match = new() { Header = "Match", ItemsSource = new[] { "Contains", "Starts With" }, SelectedIndex = 0 };
    private IReadOnlyList<SuggestedText> found = [];
    private CancellationTokenSource? searching;

    public SuggestBox(TextField text, Action<SuggestedText> chosen)
    {
        this.text = text;
        IsTabStop = false;
        box = new AutoSuggestBox
        {
            Header = text.Label, Text = text.Value, UpdateTextOnSelect = false,
            ItemTemplate = (DataTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load(ItemTemplateXaml),
        };
        AutomationProperties.SetAutomationId(box, $"{text.Key}Field");
        AutomationProperties.SetName(box, text.Label);
        AutomationProperties.SetLiveSetting(message, AutomationLiveSetting.Polite);
        box.GotFocus += (_, _) => ShowKnown();
        box.TextChanged += async (_, change) =>
        {
            Warn();
            if (change.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
            {
                found = [];
                ShowKnown();
                await SearchAsync();
            }
        };
        box.QuerySubmitted += (_, query) =>
        {
            if (query.ChosenSuggestion is SuggestedText option)
            {
                found = [];
                box.Text = option.Value;
                chosen(option);
            }
        };
        Content = new StackPanel { Spacing = 4, Children = { box, message } };
        if (text.StartSearch is not null)
        {
            AutomationProperties.SetAutomationId(match, $"{text.Key}Match");
            match.SelectionChanged += async (_, _) => await SearchAsync();
            ((StackPanel)Content).Children.Insert(1, match);
        }

        Unloaded += (_, _) => searching?.Cancel();
        Warn();
    }

    public string Text
    {
        get => TypedText.Of(box);
        set
        {
            found = [];
            box.Text = value;
        }
    }

    private IEnumerable<SuggestedText> Known => text.Suggestions
        .Where(known => known.Contains(box.Text.Trim(), StringComparison.CurrentCultureIgnoreCase) && known != box.Text)
        .Select(known => new SuggestedText(known, known, ""));

    private void ShowKnown() => Show([.. Known, .. found]);

    private void Show(List<SuggestedText> options)
    {
        box.ItemsSource = options;
        box.IsSuggestionListOpen = options.Count > 0;
    }

    private void Warn() => Say(text.Warning?.Invoke(box.Text));

    private void Say(string? words)
    {
        message.Text = words ?? "";
        message.Visibility = string.IsNullOrEmpty(words) ? Visibility.Collapsed : Visibility.Visible;
    }

    private async Task SearchAsync()
    {
        searching?.Cancel();
        if ((match.SelectedIndex == 1 ? text.StartSearch : text.Search) is not { } search)
        {
            return;
        }

        using var current = new CancellationTokenSource();
        searching = current;
        try
        {
            await Task.Delay(TypingPause, current.Token);
            var results = await search(box.Text.Trim(), current.Token);
            current.Token.ThrowIfCancellationRequested();
            found = results;
            ShowKnown();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            if (!current.IsCancellationRequested)
            {
                Say(Problems.Describe(exception));
            }
        }
        finally
        {
            if (searching == current)
            {
                searching = null;
            }
        }
    }
}

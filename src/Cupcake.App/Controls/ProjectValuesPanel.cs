using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace Cupcake.App.Controls;

public sealed partial class ProjectValuesPanel : UserControl
{
    private const double ListHeight = 160;
    private readonly ProjectValuesField field;
    private readonly Action<RowList<FormOption>> fill;
    private readonly StackPanel content = new() { Spacing = 8 };
    private readonly TextBlock result = new() { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
    private bool hasOpened;

    public ProjectValuesPanel(ProjectValuesField field, Action<RowList<FormOption>> fill)
    {
        this.field = field;
        this.fill = fill;
        IsTabStop = false;
        Visibility = Visibility.Collapsed;
        Content = content;
        AutomationProperties.SetAutomationId(result, "ProjectValueResult");
        AutomationProperties.SetLiveSetting(result, AutomationLiveSetting.Polite);
        Loaded += async (_, _) => await OpenAsync();
    }

    private async Task OpenAsync()
    {
        if (hasOpened)
        {
            return;
        }

        hasOpened = true;
        ProjectValues values;
        try
        {
            values = await field.Load(CancellationToken.None);
        }
        catch (Exception)
        {
            return;
        }

        Add("Project Session Annotations", "ProjectSessionValues", values.SessionNotes);
        Add("Project History", "ProjectHistoryValues", values.History);
        if (content.Children.Count > 0)
        {
            content.Children.Add(result);
            Visibility = Visibility.Visible;
        }
    }

    private void Add(string title, string id, RowList<string> values)
    {
        if (values.Count == 0)
        {
            return;
        }

        var list = new ListView
        {
            MaxHeight = ListHeight, SelectionMode = ListViewSelectionMode.None, IsItemClickEnabled = true, ItemsSource = values.ToList(),
        };
        AutomationProperties.SetAutomationId(list, id);
        AutomationProperties.SetName(list, title);
        list.ItemClick += (_, click) => Pick((string)click.ClickedItem);
        content.Children.Add(new TextBlock { Text = title });
        content.Children.Add(list);
    }

    private void Pick(string value)
    {
        var fields = field.Fill(value);
        if (fields.Count > 0)
        {
            fill(fields);
        }

        result.Text = fields.Count > 0 ? $"Filled in {value}." : $"“{value}” doesn't fit the fields of this column.";
        result.Visibility = Visibility.Visible;
    }
}

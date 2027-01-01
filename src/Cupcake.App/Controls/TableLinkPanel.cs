using Cupcake.Core.Editing;
using Cupcake.Core.Sync;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace Cupcake.App.Controls;

public sealed partial class TableLinkPanel : UserControl
{
    private readonly TextBlock explanation = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBox address = new() { IsReadOnly = true, TextWrapping = TextWrapping.Wrap };
    private readonly Button copy = CreateButton("Copy Link", "CopyLinkButton");
    private readonly Button generate = CreateButton("Generate Link", "GenerateLinkButton");
    private readonly Button revoke = CreateButton("Revoke Link", "RevokeLinkButton");
    private readonly TextBlock result = new() { TextWrapping = TextWrapping.Wrap };
    private string? link;

    public TableLinkPanel(TableLinkField field)
    {
        link = field.Link;
        IsTabStop = false;
        address.Header = field.Label;
        AutomationProperties.SetAutomationId(address, "TableShareLink");
        AutomationProperties.SetAutomationId(result, "ShareResult");
        AutomationProperties.SetLiveSetting(result, AutomationLiveSetting.Polite);
        copy.Click += async (_, _) => result.Text = await ClipboardText.CopyAsync(link!);
        generate.Click += async (_, _) => await RunAsync(async () => link = await field.Generate(CancellationToken.None));
        revoke.Click += async (_, _) => await RunAsync(async () =>
        {
            await field.Revoke(CancellationToken.None);
            link = null;
        });
        Content = new StackPanel
        {
            Spacing = 12,
            Children =
            {
                address, explanation,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { copy, revoke, generate } },
                result,
            },
        };
        Show();
    }

    private static Button CreateButton(string text, string id)
    {
        var button = new Button { Content = text };
        AutomationProperties.SetAutomationId(button, id);
        return button;
    }

    private void Show()
    {
        var isShared = link is not null;
        address.Text = link ?? "";
        explanation.Text = isShared
            ? "Anyone with this link can view this table without signing in. They can't edit it."
            : "Generate a read-only link anyone can open to view this table, without needing an account.";
        address.Visibility = copy.Visibility = revoke.Visibility = isShared ? Visibility.Visible : Visibility.Collapsed;
        generate.Visibility = isShared ? Visibility.Collapsed : Visibility.Visible;
    }

    private async Task RunAsync(Func<Task> work)
    {
        generate.IsEnabled = revoke.IsEnabled = false;
        result.Text = "";
        try
        {
            await work();
            Show();
            generate.IsEnabled = true;
            (link is null ? generate : copy).Focus(FocusState.Programmatic);
        }
        catch (Exception exception)
        {
            result.Text = Problems.Describe(exception);
        }

        generate.IsEnabled = revoke.IsEnabled = true;
    }
}

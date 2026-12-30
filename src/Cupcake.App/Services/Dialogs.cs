using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Cupcake.App.Services;

public static class Dialogs
{
    public static async Task<bool> ConfirmAsync(
        FrameworkElement owner, string title, string message, string confirm, string cancel = "Cancel", bool isDestructive = true)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = owner.XamlRoot,
            Title = title,
            Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = confirm,
            CloseButtonText = cancel,
            DefaultButton = isDestructive ? ContentDialogButton.Close : ContentDialogButton.Primary,
        };
        AutomationProperties.SetAutomationId(dialog, "ConfirmDialog");
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    public static async Task ReportAsync(FrameworkElement owner, string title, string message) =>
        await new ContentDialog
        {
            XamlRoot = owner.XamlRoot,
            Title = title,
            Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
            CloseButtonText = "OK",
        }.ShowAsync();
}

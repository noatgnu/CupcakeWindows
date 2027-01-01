using Cupcake.App.ViewModels;
using Cupcake.App.Views;
using Cupcake.Core.Editing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Cupcake.App.Services;

public static class RecordDialog
{
    private const double Width = 640;
    private const double Height = 520;
    private const double WindowMargin = 96;
    private const double DialogChrome = 220;
    private const double DialogPadding = 24;

    public static async Task<EditOption?> ShowAsync(FrameworkElement owner, DetailViewModel shown)
    {
        var window = owner.XamlRoot.Size;
        var dialog = new ContentDialog
        {
            XamlRoot = owner.XamlRoot,
            CloseButtonText = "Done",
            DefaultButton = ContentDialogButton.Close,
            Content = new DetailView
            {
                ViewModel = shown,
                ShowsHeading = false,
                Width = Math.Max(0, Math.Min(Width, window.Width - WindowMargin)),
                Height = Math.Max(0, Math.Min(Height, window.Height - DialogChrome)),
                Margin = new Thickness(-DialogPadding, 0, -DialogPadding, 0),
            },
        };
        dialog.Resources["ContentDialogMaxWidth"] = Width + WindowMargin;
        AutomationProperties.SetAutomationId(dialog, "RecordDialog");
        shown.PropertyChanged += (_, _) => Update();
        Update();
        using (shown)
        {
            _ = shown.OpenAsync();
            return await dialog.ShowAsync() == ContentDialogResult.Primary ? shown.Edits.FirstOrDefault() : null;
        }

        void Update()
        {
            dialog.Title = shown.Title;
            dialog.PrimaryButtonText = shown.Edits.FirstOrDefault()?.Label ?? "";
        }
    }
}

using Cupcake.Core.Browsing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Cupcake.App.Controls;

public sealed partial class PngView : UserControl
{
    public static readonly DependencyProperty ItemProperty = DependencyProperty.Register(
        nameof(Item), typeof(ImageItem), typeof(PngView), new PropertyMetadata(null, (view, _) => ((PngView)view).Update()));

    private const double MaximumSize = 240;

    public PngView()
    {
        IsTabStop = false;
        HorizontalAlignment = HorizontalAlignment.Left;
    }

    public ImageItem? Item
    {
        get => (ImageItem?)GetValue(ItemProperty);
        set => SetValue(ItemProperty, value);
    }

    private async void Update()
    {
        Content = null;
        if (Item is not { } item)
        {
            return;
        }

        try
        {
            var encoded = item.PngBase64;
            var picture = await Pictures.LoadAsync(
                Convert.FromBase64String(encoded[(encoded.IndexOf(',', StringComparison.Ordinal) + 1)..]), MaximumSize, MaximumSize);
            if (Item == item)
            {
                AutomationProperties.SetName(picture, $"Picture of {item.Description}");
                Content = picture;
            }
        }
        catch (Exception)
        {
            Content = new TextBlock { Text = "Cupcake can't show this picture." };
        }
    }
}

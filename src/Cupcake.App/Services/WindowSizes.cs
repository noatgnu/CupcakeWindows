using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;

namespace Cupcake.App.Services;

internal static class WindowSizes
{
    public static void Fit(this AppWindow window, FrameworkElement root, SizeInt32 size)
    {
        var scale = root.XamlRoot.RasterizationScale;
        var area = DisplayArea.GetFromWindowId(window.Id, DisplayAreaFallback.Nearest).WorkArea;
        window.ResizeClient(new SizeInt32(
            Math.Min((int)(size.Width * scale), area.Width), Math.Min((int)(size.Height * scale), area.Height)));
    }
}

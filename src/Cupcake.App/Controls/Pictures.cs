using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage.Streams;

namespace Cupcake.App.Controls;

public static class Pictures
{
    public static async Task<Image> LoadAsync(byte[] data, double maximumWidth, double maximumHeight)
    {
        using var stream = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(stream.GetOutputStreamAt(0)))
        {
            writer.WriteBytes(data);
            await writer.StoreAsync();
            await writer.FlushAsync();
        }

        var bitmap = new BitmapImage();
        await bitmap.SetSourceAsync(stream);
        return new Image
        {
            Source = bitmap,
            MaxWidth = Math.Min(maximumWidth, bitmap.PixelWidth),
            MaxHeight = Math.Min(maximumHeight, bitmap.PixelHeight),
            Stretch = Stretch.Uniform,
        };
    }
}

using Cupcake.Core.Sync;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Cupcake.App.Controls;

public static class Pictures
{
    private const double StoredSize = 800;

    public static async Task<string> ShrinkAsync(string path)
    {
        try
        {
            using var file = File.OpenRead(path);
            using var source = file.AsRandomAccessStream();
            var decoder = await BitmapDecoder.CreateAsync(source);
            var scale = Math.Min(1, StoredSize / Math.Max(decoder.OrientedPixelWidth, decoder.OrientedPixelHeight));
            var transform = new BitmapTransform
            {
                ScaledWidth = (uint)Math.Max(Math.Round(decoder.PixelWidth * scale), 1),
                ScaledHeight = (uint)Math.Max(Math.Round(decoder.PixelHeight * scale), 1),
                InterpolationMode = BitmapInterpolationMode.Fant,
            };
            using var bitmap = await decoder.GetSoftwareBitmapAsync(
                BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, transform, ExifOrientationMode.RespectExifOrientation,
                ColorManagementMode.ColorManageToSRgb);
            using var picture = new MemoryStream();
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, picture.AsRandomAccessStream());
            encoder.SetSoftwareBitmap(bitmap);
            await encoder.FlushAsync();
            return Convert.ToBase64String(picture.ToArray());
        }
        catch (Exception exception)
        {
            throw new SyncException("Cupcake can't open that picture.", exception);
        }
    }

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

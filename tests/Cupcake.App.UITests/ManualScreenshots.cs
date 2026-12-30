using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using FlaUI.Core.AutomationElements;

namespace Cupcake.App.UITests;

public sealed class ManualScreenshots(string outputDirectory)
{
    public const string DirectoryVariable = "CUPCAKE_SCREENSHOTS_DIR";
    public const string LabelVariable = "CUPCAKE_SCREENSHOTS_LABEL";
    private static readonly TimeSpan SettleTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan SettleInterval = TimeSpan.FromMilliseconds(400);

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public void Save(Window window, string lineup, string name, string caption)
    {
        var file = $"{lineup}/{name}.png";
        Directory.CreateDirectory(Path.Combine(outputDirectory, lineup));
        using (var image = CaptureSettled(window.Properties.NativeWindowHandle.Value))
        {
            image.Save(Path.Combine(outputDirectory, lineup, $"{name}.png"), ImageFormat.Png);
        }

        var manifestFile = Path.Combine(outputDirectory, "manifest.json");
        var shots = File.Exists(manifestFile)
            ? JsonSerializer.Deserialize<Manifest>(File.ReadAllText(manifestFile))?.Screenshots ?? []
            : [];
        var shot = new Shot(name, lineup, file, caption);
        var index = shots.FindIndex(existing => existing.File == file);
        if (index < 0)
        {
            shots.Add(shot);
        }
        else
        {
            shots[index] = shot;
        }

        var label = Environment.GetEnvironmentVariable(LabelVariable);
        if (string.IsNullOrEmpty(label))
        {
            label = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'+0000'", CultureInfo.InvariantCulture);
        }

        File.WriteAllText(manifestFile, JsonSerializer.Serialize(new Manifest(label, shots), Options));
    }

    private static Bitmap CaptureSettled(nint window)
    {
        var deadline = DateTime.UtcNow + SettleTimeout;
        var previous = Capture(window);
        while (DateTime.UtcNow < deadline)
        {
            Thread.Sleep(SettleInterval);
            var current = Capture(window);
            var settled = Pixels(previous).AsSpan().SequenceEqual(Pixels(current));
            previous.Dispose();
            if (settled)
            {
                return current;
            }

            previous = current;
        }

        previous.Dispose();
        throw new TimeoutException("The window kept changing, so no settled screenshot could be taken.");
    }

    private static Bitmap Capture(nint window)
    {
        if (!NativeMethods.GetWindowRect(window, out var outer))
        {
            throw new InvalidOperationException("The window has no bounds to capture.");
        }

        Marshal.ThrowExceptionForHR(NativeMethods.DwmGetWindowAttribute(
            window, NativeMethods.ExtendedFrameBounds, out var frame, Marshal.SizeOf<NativeMethods.NativeRect>()));
        using var full = new Bitmap(outer.Right - outer.Left, outer.Bottom - outer.Top, PixelFormat.Format32bppRgb);
        using (var graphics = Graphics.FromImage(full))
        {
            var deviceContext = graphics.GetHdc();
            try
            {
                if (!NativeMethods.PrintWindow(window, deviceContext, NativeMethods.RenderFullContent))
                {
                    throw new InvalidOperationException("The window could not be captured.");
                }
            }
            finally
            {
                graphics.ReleaseHdc(deviceContext);
            }
        }

        var visible = Rectangle.FromLTRB(
            frame.Left - outer.Left, frame.Top - outer.Top, frame.Right - outer.Left, frame.Bottom - outer.Top);
        return full.Clone(visible, PixelFormat.Format24bppRgb);
    }

    private static byte[] Pixels(Bitmap image)
    {
        using var stream = new MemoryStream();
        image.Save(stream, ImageFormat.Bmp);
        return stream.ToArray();
    }

    private sealed record Shot(
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("lineup")] string Lineup,
        [property: JsonPropertyName("file")] string File,
        [property: JsonPropertyName("caption")] string Caption);

    private sealed record Manifest(
        [property: JsonPropertyName("label")] string? Label,
        [property: JsonPropertyName("screenshots")] List<Shot> Screenshots);
}

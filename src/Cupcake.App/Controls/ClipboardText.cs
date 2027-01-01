using Windows.ApplicationModel.DataTransfer;

namespace Cupcake.App.Controls;

internal static class ClipboardText
{
    private const int Attempts = 10;
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(100);

    public static async Task<string> CopyAsync(string link)
    {
        var package = new DataPackage();
        package.SetText(link);
        for (var attempt = 1; attempt <= Attempts; attempt++)
        {
            try
            {
                Clipboard.SetContent(package);
                Clipboard.Flush();
                return "Link copied.";
            }
            catch (Exception) when (attempt < Attempts)
            {
                await Task.Delay(Pause);
            }
            catch (Exception)
            {
                break;
            }
        }

        return "Another app is using the clipboard. Try again.";
    }
}

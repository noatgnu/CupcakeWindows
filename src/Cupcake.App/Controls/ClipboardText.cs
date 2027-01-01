using Windows.ApplicationModel.DataTransfer;

namespace Cupcake.App.Controls;

internal static class ClipboardText
{
    public static string Copy(string link)
    {
        var package = new DataPackage();
        package.SetText(link);
        try
        {
            Clipboard.SetContent(package);
            Clipboard.Flush();
            return "Link copied.";
        }
        catch (Exception)
        {
            return "Another app is using the clipboard. Try again.";
        }
    }
}

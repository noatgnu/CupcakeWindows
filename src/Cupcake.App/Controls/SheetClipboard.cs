using Cupcake.App.ViewModels;
using Windows.ApplicationModel.DataTransfer;

namespace Cupcake.App.Controls;

internal static class SheetClipboard
{
    private const string Busy = "Another app is using the clipboard. Try again.";

    public static void Copy(SheetViewModel sheet)
    {
        if (!sheet.HasCells)
        {
            return;
        }

        var package = new DataPackage();
        package.SetText(sheet.Copy());
        try
        {
            Clipboard.SetContent(package);
            Clipboard.Flush();
        }
        catch (Exception)
        {
            sheet.Problem = Busy;
        }
    }

    public static async Task<string> ReadAsync()
    {
        try
        {
            var content = Clipboard.GetContent();
            return content.Contains(StandardDataFormats.Text) ? await content.GetTextAsync() : "";
        }
        catch (Exception)
        {
            return "";
        }
    }
}

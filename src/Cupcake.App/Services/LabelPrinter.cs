using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Printing;
using Windows.Foundation;
using Windows.Graphics.Printing;

namespace Cupcake.App.Services;

public sealed class LabelPrinter
{
    private readonly PrintDocument document = new();
    private readonly PrintManager manager;
    private readonly nint window;
    private readonly string title;
    private readonly Func<Size, UIElement> draw;
    private readonly IPrintDocumentSource source;
    private readonly TaskCompletionSource<PrintTaskCompletion> finished = new();
    private UIElement? page;

    private LabelPrinter(nint window, string title, Func<Size, UIElement> draw)
    {
        this.window = window;
        this.title = title;
        this.draw = draw;
        manager = PrintManagerInterop.GetForWindow(window);
        source = document.DocumentSource;
        document.Paginate += (_, paper) =>
        {
            page = this.draw(paper.PrintTaskOptions.GetPageDescription(0).PageSize);
            document.SetPreviewPageCount(1, PreviewPageCountType.Final);
        };
        document.GetPreviewPage += (_, wanted) => document.SetPreviewPage(wanted.PageNumber, page);
        document.AddPages += (_, _) =>
        {
            document.AddPage(page);
            document.AddPagesComplete();
        };
    }

    public static async Task<bool> PrintAsync(WindowId window, string title, Func<Size, UIElement> draw)
    {
        var printer = new LabelPrinter(Win32Interop.GetWindowFromWindowId(window), title, draw);
        printer.manager.PrintTaskRequested += printer.OnRequested;
        try
        {
            return await PrintManagerInterop.ShowPrintUIForWindowAsync(printer.window)
                && await printer.finished.Task switch
                {
                    PrintTaskCompletion.Failed => throw new IOException(),
                    PrintTaskCompletion.Submitted => true,
                    _ => false,
                };
        }
        finally
        {
            printer.manager.PrintTaskRequested -= printer.OnRequested;
        }
    }

    private void OnRequested(PrintManager sender, PrintTaskRequestedEventArgs request)
    {
        var task = request.Request.CreatePrintTask(title, wanted => wanted.SetSource(source));
        task.Completed += (_, result) => finished.TrySetResult(result.Completion);
    }
}

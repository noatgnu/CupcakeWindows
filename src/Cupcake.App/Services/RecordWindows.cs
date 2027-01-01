using Cupcake.App.ViewModels;
using Cupcake.Core.Browsing;

namespace Cupcake.App.Services;

public sealed class RecordWindows(ShellViewModel shell)
{
    private readonly Dictionary<RecordLink, RecordWindow> windows = [];

    public void Open(RecordLink link)
    {
        if (!windows.TryGetValue(link, out var window))
        {
            window = new RecordWindow(shell.CreateRecordWindow(link), link);
            window.Closed += (_, _) => windows.Remove(link);
            windows[link] = window;
        }

        window.Activate();
    }

    public void CloseAll()
    {
        foreach (var window in windows.Values.ToList())
        {
            window.Close();
        }
    }
}

using Cupcake.App.ViewModels;
using Cupcake.Core.Editing;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace Cupcake.App.Services;

public sealed class SdrfWindows
{
    private readonly SdrfLibrary library;
    private readonly Func<Task> sendChanges;
    private readonly DispatcherQueue dispatcher = DispatcherQueue.GetForCurrentThread();
    private readonly Dictionary<Guid, Window> editors = [];
    private Window? browser;

    public SdrfWindows(SdrfLibrary library, Func<Task> sendChanges)
    {
        this.library = library;
        this.sendChanges = sendChanges;
        library.Documents.Changed += () => dispatcher.TryEnqueue(CloseDeleted);
    }

    public void Open(DocumentWindow window)
    {
        if (window.DocumentId is not { } id)
        {
            browser ??= Track(new SdrfWindow(CreateList(), library, FinishAsync), () => browser = null);
            browser.Activate();
            return;
        }

        library.Documents.Require(id);
        if (!editors.TryGetValue(id, out var editor))
        {
            var edits = library.Edit(id);
            editor = Track(
                new SdrfWindow(new DetailViewModel(edits.Page, new SheetEditor(edits)), edits, FinishAsync, new SampleCountViewModel(library.Documents, id, edits)),
                () => editors.Remove(id));
            editors[id] = editor;
        }

        editor.Activate();
    }

    public void CloseAll()
    {
        browser?.Close();
        Close(editors.Keys);
    }

    private static Window Track(Window window, Action closed)
    {
        window.Closed += (_, _) => closed();
        return window;
    }

    private DetailViewModel CreateList() => new(library.Page);

    private Task FinishAsync(EditResult result)
    {
        if (result.OpensWindow is { } window)
        {
            Open(window);
        }

        return result.SendsChanges ? sendChanges() : Task.CompletedTask;
    }

    private void CloseDeleted() => Close(editors.Keys.Where(id => library.Documents.Find(id) is null));

    private void Close(IEnumerable<Guid> documents)
    {
        foreach (var id in documents.ToList())
        {
            editors[id].Close();
        }
    }
}

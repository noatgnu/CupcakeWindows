using Cupcake.App.ViewModels;
using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Cupcake.Core.Sync;
using Microsoft.UI.Xaml;

namespace Cupcake.App.Services;

public sealed class EditFlow(FrameworkElement owner, Action<RecordLink>? openLink = null)
{
    private EditOption? running;
    private Task dialogClosed = Task.CompletedTask;

    public async Task RunAsync(
        IRecordEditor editor, EditOption option, Func<EditResult, Task> finish, Func<RecordLink, DetailViewModel>? createDetail = null)
    {
        if (option == running)
        {
            return;
        }

        running = option;
        var previous = dialogClosed;
        var closed = new TaskCompletionSource();
        dialogClosed = closed.Task;
        await previous;
        EditOption? next = null;
        try
        {
            var form = await editor.OpenAsync(option.Edit);
            var result = await EditDialog.ShowAsync(owner, form, openLink);
            while (result?.Next is { } step)
            {
                result = await EditDialog.ShowAsync(owner, step, openLink);
            }

            if (result?.Report is { } report)
            {
                await Dialogs.ReportAsync(owner, report.Title, report.Message);
            }

            if (result?.File is { } file)
            {
                await FileSaver.SaveAsync(owner, file);
            }

            if (result?.Presents is { } presented && createDetail is not null)
            {
                next = await RecordDialog.ShowAsync(owner, createDetail(presented));
            }

            running = null;
            closed.SetResult();
            if (result is not null)
            {
                if (result.OpensPage is { } page)
                {
                    await Windows.System.Launcher.LaunchUriAsync(page);
                }

                await finish(result);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            await Dialogs.ReportAsync(owner, $"{option.Label} didn't work", Problems.Describe(exception));
        }
        finally
        {
            if (closed.TrySetResult())
            {
                running = null;
            }
        }

        if (next is not null)
        {
            await RunAsync(editor, next, finish, createDetail);
        }
    }
}

namespace Cupcake.App.ViewModels;

public sealed partial class Reloader(Func<CancellationToken, Task> load) : IDisposable
{
    private CancellationTokenSource? running;
    private bool runsAgain;
    private bool isDisposed;

    public Task RestartAsync()
    {
        running?.Cancel();
        return RunAsync();
    }

    public void Request()
    {
        if (running is null)
        {
            _ = RunAsync();
        }
        else
        {
            runsAgain = true;
        }
    }

    public void Dispose()
    {
        isDisposed = true;
        running?.Cancel();
    }

    private async Task RunAsync()
    {
        if (isDisposed)
        {
            return;
        }

        using var current = new CancellationTokenSource();
        running = current;
        try
        {
            do
            {
                runsAgain = false;
                await load(current.Token);
            }
            while (runsAgain && running == current);
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            if (running == current)
            {
                running = null;
            }
        }
    }
}

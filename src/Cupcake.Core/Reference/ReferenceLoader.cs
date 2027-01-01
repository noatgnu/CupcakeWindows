using System.Globalization;
using Cupcake.Core.Sync;

namespace Cupcake.Core.Reference;

public enum ReferenceStage
{
    Downloading,
    Importing,
}

public sealed record ReferenceProgress(int Finished, int Total, ReferenceTable? Table, ReferenceStage Stage, long Done)
{
    public long Of => Table is null ? 0 : Stage == ReferenceStage.Downloading ? Table.CompressedBytes : Table.RowCount;

    public string Overall => Total > 1 ? string.Create(CultureInfo.CurrentCulture, $"{Finished} of {Total} data sets processed") : "";

    public string Current => Table is null ? "Loading available reference data…"
        : Stage == ReferenceStage.Downloading
            ? $"Downloading · {FileSizes.Text(Math.Min(Done, Of))} of {FileSizes.Text(Of)}"
            : string.Create(CultureInfo.CurrentCulture, $"Importing · {Done:N0} of {Of:N0} rows processed");
}

public static class FileSizes
{
    private static readonly string[] Units = ["bytes", "KB", "MB", "GB"];

    public static string Text(long bytes)
    {
        var size = (double)bytes;
        var unit = 0;
        while (size >= 1000 && unit < Units.Length - 1)
        {
            size /= 1000;
            unit++;
        }

        return string.Create(CultureInfo.CurrentCulture, $"{(unit < 2 ? $"{size:0}" : $"{size:0.0}")} {Units[unit]}");
    }
}

public sealed class ReferenceLoader(ReferenceRelease release, ReferenceStore store, string stagingDirectory)
{
    private readonly Lock running = new();
    private CancellationTokenSource? current;

    public event Action? Changed;

    public ReferenceStore Store => store;

    public ReferenceProgress? Progress { get; private set; }

    public Task<IReadOnlyList<ReferenceTable>> TablesAsync(CancellationToken cancellationToken = default) => release.TablesAsync(cancellationToken);

    public async Task<IReadOnlyList<string>> RunAsync(IReadOnlyList<ReferenceTable>? tables = null)
    {
        using var cancellation = new CancellationTokenSource();
        lock (running)
        {
            if (current is not null)
            {
                return [];
            }

            current = cancellation;
        }

        try
        {
            Show(new ReferenceProgress(0, 0, null, ReferenceStage.Downloading, 0));
            return await LoadAsync(tables ?? await release.TablesAsync(cancellation.Token).ConfigureAwait(false), cancellation.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return [];
        }
        finally
        {
            lock (running)
            {
                current = null;
            }

            Show(null);
        }
    }

    public void Cancel()
    {
        lock (running)
        {
            current?.Cancel();
        }
    }

    private async Task<IReadOnlyList<string>> LoadAsync(IReadOnlyList<ReferenceTable> tables, CancellationToken cancellationToken)
    {
        var failed = new List<string>();
        foreach (var (index, table) in tables.Index())
        {
            var file = Path.Combine(stagingDirectory, $"{table.Name}-{Guid.NewGuid():N}.sqlite");
            try
            {
                Show(new ReferenceProgress(index, tables.Count, table, ReferenceStage.Downloading, 0));
                await release.DownloadAsync(
                    table, file, new Steps<long>(done => done, table.CompressedBytes, done => Show(new ReferenceProgress(index, tables.Count, table, ReferenceStage.Downloading, done))),
                    cancellationToken).ConfigureAwait(false);
                Show(new ReferenceProgress(index, tables.Count, table, ReferenceStage.Importing, 0));
                await store.ImportAsync(
                    table.Name, file, new Steps<int>(done => done, table.RowCount, done => Show(new ReferenceProgress(index, tables.Count, table, ReferenceStage.Importing, done))),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (SyncException exception)
            {
                failed.Add($"{table.Title}: {exception.Message}");
            }
            finally
            {
                Discard(file);
            }
        }

        return failed;
    }

    private static void Discard(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private void Show(ReferenceProgress? progress)
    {
        Progress = progress;
        Changed?.Invoke();
    }

    private sealed class Steps<T>(Func<T, long> amount, long total, Action<long> report) : IProgress<T>
    {
        private const int Shown = 200;
        private long next;

        public void Report(T value)
        {
            var done = amount(value);
            if (done >= next || done >= total)
            {
                next = done + (total / Shown);
                report(done);
            }
        }
    }
}

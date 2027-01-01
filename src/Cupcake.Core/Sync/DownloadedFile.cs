namespace Cupcake.Core.Sync;

public interface IFileToSave : IDisposable
{
    string Name { get; }

    Task SaveToAsync(string destination, CancellationToken cancellationToken = default);
}

public sealed class DownloadedFile : IFileToSave
{
    private readonly string directory;

    private DownloadedFile(string directory, string name)
    {
        this.directory = directory;
        Name = name;
    }

    public string Name { get; }

    internal string Path => System.IO.Path.Combine(directory, Name);

    public async Task SaveToAsync(string destination, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var source = File.OpenRead(Path);
            await using var target = File.Create(destination);
            await source.CopyToAsync(target, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new SyncException("Cupcake couldn't save the file there.", exception);
        }
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    internal static DownloadedFile Create(string name)
    {
        var safe = string.Concat(name.Select(letter => char.IsControl(letter) || "<>:\"/\\|?*".Contains(letter) ? '_' : letter)).Trim(' ', '.');
        return new DownloadedFile(Directory.CreateTempSubdirectory("cupcake-").FullName, safe.Length > 0 ? safe : "download");
    }
}

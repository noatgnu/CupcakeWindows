using System.Security.Cryptography;
using Cupcake.Core.Networking;
using Cupcake.Core.Storage;

namespace Cupcake.Core.Sync;

public sealed class PendingAttachments(NotebookPaths paths)
{
    public string PathFor(string fileName) =>
        fileName.Length > 0 && fileName is not "." and not ".." && fileName.IndexOfAny(['/', '\\', ':']) < 0
            ? Path.Combine(paths.AttachmentsDirectory, fileName)
            : throw new SyncException("The file for this note has a name Cupcake can't use.");

    public void Remove(string fileName)
    {
        try
        {
            File.Delete(PathFor(fileName));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    internal Task<string> KeepCopyAsync(Guid clientId, string file, CancellationToken cancellationToken) => KeepAsync(
        clientId,
        Path.GetExtension(file).ToLowerInvariant(),
        async target =>
        {
            await using var from = File.OpenRead(file);
            await from.CopyToAsync(target, cancellationToken).ConfigureAwait(false);
        });

    internal Task<string> KeepTextAsync(Guid clientId, string extension, string text, CancellationToken cancellationToken) =>
        KeepAsync(clientId, extension, target => target.WriteAsync(System.Text.Encoding.UTF8.GetBytes(text), cancellationToken).AsTask());

    internal void CopyFrom(PendingAttachments source, string fileName)
    {
        var file = source.PathFor(fileName);
        if (File.Exists(file))
        {
            Directory.CreateDirectory(paths.AttachmentsDirectory);
            File.Copy(file, PathFor(fileName), overwrite: true);
        }
    }

    internal async Task AddToAsync(MultipartForm form, string fileName, string annotationType, CancellationToken cancellationToken)
    {
        byte[] data;
        try
        {
            data = await File.ReadAllBytesAsync(PathFor(fileName), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            throw new SyncException("The file for this note is missing from this computer.", exception);
        }

        form.AddField("sha256", Convert.ToHexStringLower(SHA256.HashData(data)))
            .AddField("filename", fileName)
            .AddFile("file", fileName, MediaType(annotationType, Path.GetExtension(fileName)), data);
    }

    private async Task<string> KeepAsync(Guid clientId, string extension, Func<Stream, Task> write)
    {
        var name = $"{clientId}{extension}";
        var path = PathFor(name);
        try
        {
            Directory.CreateDirectory(paths.AttachmentsDirectory);
            await using var target = File.Create(path);
            await write(target).ConfigureAwait(false);
            return target.Length > 0 ? name : throw new SyncException("That file is empty.");
        }
        catch (Exception exception)
        {
            Remove(name);
            throw exception is IOException or UnauthorizedAccessException
                ? new SyncException("Cupcake couldn't copy that file into this notebook.", exception)
                : exception;
        }
    }

    private static string MediaType(string annotationType, string extension) => annotationType switch
    {
        "audio" => extension.ToLowerInvariant() switch
        {
            ".mp3" => "audio/mpeg",
            ".wav" => "audio/wav",
            _ => "audio/m4a",
        },
        "image" => extension.Equals(".png", StringComparison.OrdinalIgnoreCase) ? "image/png" : "image/jpeg",
        "sketch" => "application/json",
        "video" => extension.ToLowerInvariant() switch
        {
            ".mov" => "video/quicktime",
            ".m4v" => "video/x-m4v",
            _ => "video/mp4",
        },
        _ => "application/octet-stream",
    };
}

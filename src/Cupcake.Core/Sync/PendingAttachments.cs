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

    private static string MediaType(string annotationType, string extension) => annotationType switch
    {
        "audio" => "audio/m4a",
        "image" => "image/jpeg",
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

using System.Security.Cryptography;
using Cupcake.Core.Networking;
using Cupcake.Core.Sync;

namespace Cupcake.Core.Editing;

internal static class FileUpload
{
    private const string Unknown = "application/octet-stream";

    public static async Task AddToAsync(MultipartForm form, string path, CancellationToken cancellationToken)
    {
        byte[] data;
        try
        {
            data = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new SyncException("Cupcake can't read that file.", exception);
        }

        if (data.Length == 0)
        {
            throw new SyncException("That file is empty.");
        }

        var name = Path.GetFileName(path);
        var mediaType = MediaType(Path.GetExtension(path));
        form.AddField("annotation_type", AnnotationType(mediaType))
            .AddField("auto_transcribe", "false")
            .AddField("sha256", Convert.ToHexStringLower(SHA256.HashData(data)))
            .AddField("filename", name)
            .AddFile("file", name, mediaType, data);
    }

    public static void RequireLinked(long? serverId, string? problem)
    {
        if (serverId is null)
        {
            throw new SyncException(problem ?? "The file was uploaded but not attached.");
        }
    }

    private static string AnnotationType(string mediaType) =>
        mediaType.Split('/')[0] is "image" or "video" or "audio" ? mediaType.Split('/')[0] : "file";

    private static string MediaType(string extension) => extension.ToLowerInvariant() switch
    {
        ".pdf" => "application/pdf",
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        ".mp4" or ".m4v" => "video/mp4",
        ".mov" => "video/quicktime",
        ".mp3" => "audio/mpeg",
        ".m4a" => "audio/m4a",
        ".wav" => "audio/wav",
        ".txt" => "text/plain",
        ".csv" => "text/csv",
        _ => Unknown,
    };
}

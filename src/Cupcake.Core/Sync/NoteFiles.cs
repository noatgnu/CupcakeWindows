using System.Globalization;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;

namespace Cupcake.Core.Sync;

internal sealed class NoteFiles(SyncConnection connection)
{
    private const int MaximumExtensionLength = 6;
    private const string MissingFile = "The file for this note is missing from this computer.";

    public static Task<string> OpenSavedAsync(Notebook notebook, NoteKind kind, Guid clientId, CancellationToken cancellationToken) => kind switch
    {
        NoteKind.Step => OpenSavedAsync<CachedStepAnnotation>(notebook, kind, clientId, cancellationToken),
        NoteKind.Session => OpenSavedAsync<CachedSessionAnnotation>(notebook, kind, clientId, cancellationToken),
        NoteKind.Job => OpenSavedAsync<CachedInstrumentJobNote>(notebook, kind, clientId, cancellationToken),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    public Task<string> OpenAsync(NoteKind kind, Guid clientId, CancellationToken cancellationToken) => kind switch
    {
        NoteKind.Step => OpenAsync<CachedStepAnnotation, StepAnnotationDto>(
            "step-annotations/", kind, clientId, dto => dto.FileUrl, cancellationToken),
        NoteKind.Session => OpenAsync<CachedSessionAnnotation, SessionAnnotationDto>(
            "session-annotations/", kind, clientId, dto => dto.FileUrl, cancellationToken),
        NoteKind.Job => OpenAsync<CachedInstrumentJobNote, InstrumentJobAnnotationDto>(
            "instrument-job-annotations/", kind, clientId, dto => dto.FileUrl, cancellationToken),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    private static string ExtensionFor(string annotationType, Uri url)
    {
        var extension = Path.GetExtension(url.AbsolutePath).ToLowerInvariant();
        return extension.Length is > 1 and <= MaximumExtensionLength && extension.Skip(1).All(char.IsAsciiLetterOrDigit)
            ? extension
            : annotationType switch
            {
                "audio" => ".m4a",
                "video" => ".mp4",
                "sketch" => ".json",
                _ => ".jpg",
            };
    }

    private async Task<string> OpenAsync<TRow, TDto>(
        string path, NoteKind kind, Guid clientId, Func<TDto, string?> fileUrl, CancellationToken cancellationToken)
        where TRow : class, IAnnotation, IServerLinked
    {
        var row = await connection.ReadAsync(context => context.RequireAsync<TRow>(clientId, cancellationToken)).ConfigureAwait(false);
        if (SavedFile(connection.Notebook, kind, row) is { } saved)
        {
            return saved;
        }

        var directory = connection.Notebook.Paths.MediaDirectory;
        var serverId = row.ServerId!.Value;
        var dto = await connection.GetAsync<TDto>($"{path}{serverId}/", cancellationToken).ConfigureAwait(false);
        if (fileUrl(dto) is not { } link || !Uri.TryCreate(connection.Client.BaseUrl, link, out var url))
        {
            throw new SyncException("The server has no file for this note.");
        }

        Directory.CreateDirectory(directory);
        var destination = Path.Combine(directory, NameFor(kind, serverId) + ExtensionFor(row.AnnotationType, url));
        if (await connection.Client.DownloadFileAsync(url, destination, cancellationToken: cancellationToken).ConfigureAwait(false) == 0)
        {
            File.Delete(destination);
            throw new SyncException("The server sent an empty file for this note.");
        }

        return destination;
    }

    private static async Task<string> OpenSavedAsync<TRow>(
        Notebook notebook, NoteKind kind, Guid clientId, CancellationToken cancellationToken)
        where TRow : class, IAnnotation, IServerLinked
    {
        using var context = notebook.CreateContext();
        return SavedFile(notebook, kind, await context.RequireAsync<TRow>(clientId, cancellationToken).ConfigureAwait(false))
            ?? throw new SyncException(MissingFile);
    }

    private static string? SavedFile<TRow>(Notebook notebook, NoteKind kind, TRow row)
        where TRow : IAnnotation, IServerLinked
    {
        if (row.PendingFileName is { } pending)
        {
            var file = new PendingAttachments(notebook.Paths).PathFor(pending);
            return File.Exists(file) ? file : throw new SyncException(MissingFile);
        }

        var serverId = row.ServerId ?? throw new SyncException(MissingFile);
        var directory = notebook.Paths.MediaDirectory;
        return Directory.Exists(directory)
            ? Directory.EnumerateFiles(directory, $"{NameFor(kind, serverId)}.*").FirstOrDefault(IsComplete)
            : null;
    }

    private static string NameFor(NoteKind kind, long serverId) =>
        $"{kind.ToString().ToLowerInvariant()}-{serverId.ToString(CultureInfo.InvariantCulture)}";

    private static bool IsComplete(string file) => !file.EndsWith(".partial", StringComparison.Ordinal);
}

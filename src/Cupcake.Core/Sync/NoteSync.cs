using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Sync;

internal abstract class NoteSync<TRow>(SyncConnection connection)
    where TRow : class, IAnnotation
{
    protected SyncConnection Connection { get; } = connection;

    protected abstract string Path { get; }

    protected abstract OutboxOperationType TranscriptOperation { get; }

    public async Task SendFileAsync(Guid clientId, CancellationToken cancellationToken)
    {
        using var context = Connection.Notebook.CreateContext();
        var row = await context.RequireAsync<TRow>(clientId, cancellationToken).ConfigureAwait(false);
        if (row.ServerId is not null)
        {
            return;
        }

        var form = await UploadFormAsync(context, row, cancellationToken).ConfigureAwait(false);
        var fileName = row.PendingFileName ?? throw new SyncException("The file for this note is missing from this computer.");
        var awaitsDevice = await context.TranscriptionJobs
            .AnyAsync(job => job.AnnotationClientId == clientId, cancellationToken)
            .ConfigureAwait(false);
        var transcribes = row.Transcription is null && !awaitsDevice && row.AnnotationType is "audio" or "video";
        form.AddField("annotation_type", row.AnnotationType).AddField("auto_transcribe", transcribes ? "true" : "false");
        await Connection.Attachments.AddToAsync(form, fileName, row.AnnotationType, cancellationToken).ConfigureAwait(false);
        var serverId = await UploadAsync(form, cancellationToken).ConfigureAwait(false);
        await SendScratchedAsync(serverId, row, cancellationToken).ConfigureAwait(false);
        if (row.Transcription is not null || row.Translation is not null)
        {
            await SendTranscriptAsync(serverId, row, cancellationToken).ConfigureAwait(false);
        }

        await Connection.SaveAsync(
            async save =>
            {
                var linked = await save.RequireAsync<TRow>(clientId, cancellationToken).ConfigureAwait(false);
                await save.LinkAsync(linked, serverId, cancellationToken).ConfigureAwait(false);
                linked.PendingFileName = null;
                if (row.Transcription is null && linked.Transcription is not null)
                {
                    await save.EnqueueAsync(TranscriptOperation, clientId, cancellationToken).ConfigureAwait(false);
                }
            },
            cancellationToken).ConfigureAwait(false);
        Connection.Attachments.Remove(fileName);
    }

    public async Task SendTranscriptAsync(Guid clientId, CancellationToken cancellationToken)
    {
        using var context = Connection.Notebook.CreateContext();
        var row = await context.RequireAsync<TRow>(clientId, cancellationToken).ConfigureAwait(false);
        var serverId = row.ServerId ?? throw new ParentNotSyncedException();
        if (row.Transcription is not null)
        {
            await SendTranscriptAsync(serverId, row, cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task RequestTranscriptionAsync(Guid clientId, CancellationToken cancellationToken)
    {
        using var context = Connection.Notebook.CreateContext();
        var row = await context.RequireAsync<TRow>(clientId, cancellationToken).ConfigureAwait(false);
        var serverId = row.ServerId ?? throw new ParentNotSyncedException();
        if (row.Transcription is null)
        {
            await Connection.Client.SendNoContentAsync(
                HttpMethod.Post, $"{Path}{serverId}/retrigger_transcription/", cancellationToken: cancellationToken).ConfigureAwait(false);
        }
    }

    protected virtual bool IsScratched(TRow row) => false;

    protected Task SendScratchedAsync(long serverId, TRow row, CancellationToken cancellationToken) => IsScratched(row)
        ? Connection.Client.SendWithoutReplyAsync(
            HttpMethod.Patch,
            $"{Path}{serverId}/",
            new UpdateAnnotationScratchedRequest { Scratched = true },
            cancellationToken)
        : Task.CompletedTask;

    protected static long UploadedId(long? serverId, string? warning, string? message) =>
        warning is null
            ? serverId ?? throw new SyncException(message ?? "The server did not say where it saved this note.")
            : throw new SyncException(warning);

    protected abstract Task<MultipartForm> UploadFormAsync(NotebookContext context, TRow row, CancellationToken cancellationToken);

    protected abstract Task<long> UploadAsync(MultipartForm form, CancellationToken cancellationToken);

    protected abstract Task SendTranscriptAsync(long serverId, TRow row, CancellationToken cancellationToken);
}

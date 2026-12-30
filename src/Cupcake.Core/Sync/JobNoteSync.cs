using System.Globalization;
using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Sync;

internal sealed class JobNoteSync(SyncConnection connection) : NoteSync<CachedInstrumentJobNote>(connection)
{
    protected override string Path => "instrument-job-annotations/";

    protected override OutboxOperationType TranscriptOperation => OutboxOperationType.UpdateInstrumentJobNoteTranscription;

    public async Task RefreshAsync(Guid jobClientId, long jobServerId, CancellationToken cancellationToken)
    {
        var known = await Connection.ReadAsync(async context => (
            Notes: await context.InstrumentJobNotes
                .Where(row => row.InstrumentJobClientId == jobClientId && row.ServerId != null)
                .Select(row => row.ServerId!.Value)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false),
            Annotations: await context.InstrumentJobAnnotations
                .Where(row => row.InstrumentJobClientId == jobClientId)
                .Select(row => row.ServerId)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))).ConfigureAwait(false);
        var dtos = await Connection.GetAllAsync<InstrumentJobAnnotationDto>(Path, "instrument_job", jobServerId, cancellationToken)
            .ConfigureAwait(false);
        var notes = dtos.Where(dto => dto.AnnotationType != "booking").ToList();
        var goneNotes = known.Notes.Except(notes.Select(dto => dto.Id)).Select(id => (long?)id).ToList();
        var goneAnnotations = known.Annotations.Except(dtos.Select(dto => dto.Id)).ToList();
        await Connection.SaveAsync(
            async context =>
            {
                context.RemoveRange(await context.InstrumentJobNotes
                    .Where(row => goneNotes.Contains(row.ServerId)).ToListAsync(cancellationToken).ConfigureAwait(false));
                context.RemoveRange(await context.InstrumentJobAnnotations
                    .Where(row => goneAnnotations.Contains(row.ServerId)).ToListAsync(cancellationToken).ConfigureAwait(false));
                await StoreNotesAsync(context, jobClientId, notes, cancellationToken).ConfigureAwait(false);
                await context.UpsertKeyedAsync(
                    dtos,
                    dto => dto.Id,
                    dto => new CachedInstrumentJobAnnotation { ServerId = dto.Id, InstrumentJobClientId = jobClientId },
                    (row, dto) =>
                    {
                        row.AnnotationText = dto.AnnotationText;
                        row.AnnotationType = dto.AnnotationType;
                        row.Role = dto.Role;
                        row.Order = dto.Order;
                    },
                    cancellationToken).ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(false);
    }

    public async Task SendTextAsync(Guid clientId, CancellationToken cancellationToken)
    {
        using var context = Connection.Notebook.CreateContext();
        var row = await context.RequireAsync<CachedInstrumentJobNote>(clientId, cancellationToken).ConfigureAwait(false);
        if (row.ServerId is not null)
        {
            return;
        }

        var dto = await Connection.PostAsync<CreateInstrumentJobNoteRequest, InstrumentJobAnnotationDto>(
            Path,
            new CreateInstrumentJobNoteRequest
            {
                InstrumentJob = await context.RequireServerIdAsync<CachedInstrumentJob>(row.InstrumentJobClientId, cancellationToken)
                    .ConfigureAwait(false),
                AnnotationData = new AnnotationDataRequest { Annotation = row.AnnotationText },
                Role = row.Role.Length == 0 ? null : row.Role,
            },
            cancellationToken).ConfigureAwait(false);
        await Connection.LinkAsync<CachedInstrumentJobNote>(clientId, dto.Id, linked => Apply(linked, dto), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task SendFileNoteAsync(Guid clientId, CancellationToken cancellationToken)
    {
        await SendFileAsync(clientId, cancellationToken).ConfigureAwait(false);
        using var context = Connection.Notebook.CreateContext();
        var row = await context.RequireAsync<CachedInstrumentJobNote>(clientId, cancellationToken).ConfigureAwait(false);
        try
        {
            var dto = await Connection.GetAsync<InstrumentJobAnnotationDto>($"{Path}{row.ServerId}/", cancellationToken).ConfigureAwait(false);
            await Connection.LinkAsync<CachedInstrumentJobNote>(
                clientId,
                dto.Id,
                linked =>
                {
                    var (transcription, language, translation) = (linked.Transcription, linked.Language, linked.Translation);
                    Apply(linked, dto);
                    if (transcription is not null)
                    {
                        (linked.Transcription, linked.Language, linked.Translation) = (transcription, language, translation);
                        linked.Transcribed = true;
                    }
                },
                cancellationToken).ConfigureAwait(false);
        }
        catch (ApiException)
        {
        }
    }

    protected override async Task<MultipartForm> UploadFormAsync(
        NotebookContext context, CachedInstrumentJobNote row, CancellationToken cancellationToken)
    {
        var job = await context.RequireServerIdAsync<CachedInstrumentJob>(row.InstrumentJobClientId, cancellationToken).ConfigureAwait(false);
        var form = new MultipartForm().AddField("instrument_job_id", job.ToString(CultureInfo.InvariantCulture));
        return row.Role.Length == 0 ? form : form.AddField("role", row.Role);
    }

    protected override async Task<long> UploadAsync(MultipartForm form, CancellationToken cancellationToken)
    {
        var response = await Connection.Client.SendMultipartAsync<InstrumentJobNoteUploadResponse>(
            "upload/instrument-job-annotation-chunks/", form, cancellationToken: cancellationToken).ConfigureAwait(false);
        return UploadedId(response.InstrumentJobAnnotationId, response.Warning ?? response.Error, response.Message);
    }

    protected override Task SendTranscriptAsync(long serverId, CachedInstrumentJobNote row, CancellationToken cancellationToken) =>
        Connection.PatchAsync<UpdateInstrumentJobNoteTranscriptionRequest, InstrumentJobAnnotationDto>(
            $"{Path}{serverId}/",
            new UpdateInstrumentJobNoteTranscriptionRequest
            {
                AnnotationData = new UpdateInstrumentJobNoteTranscriptionRequest.TranscriptionFields
                {
                    Transcription = row.Transcription,
                    Language = row.Language,
                    Translation = row.Translation,
                },
            },
            cancellationToken);

    private static async Task StoreNotesAsync(
        NotebookContext context, Guid jobClientId, IReadOnlyList<InstrumentJobAnnotationDto> notes, CancellationToken cancellationToken)
    {
        var edited = await context.QueuedClientIdsAsync(
            OutboxOperationType.UpdateInstrumentJobNoteTranscription, cancellationToken).ConfigureAwait(false);
        await context.UpsertLinkedAsync(
            notes,
            dto => dto.Id,
            dto => new CachedInstrumentJobNote { InstrumentJobClientId = jobClientId, AnnotationText = dto.AnnotationText ?? "" },
            (row, dto) =>
            {
                var transcript = (row.Transcription, row.Language, row.Translation, row.Transcribed);
                Apply(row, dto);
                if (edited.Contains(row.ClientId))
                {
                    (row.Transcription, row.Language, row.Translation, row.Transcribed) = transcript;
                }
            },
            cancellationToken).ConfigureAwait(false);
    }

    private static void Apply(CachedInstrumentJobNote row, InstrumentJobAnnotationDto dto)
    {
        row.AnnotationText = dto.AnnotationText ?? "";
        row.AnnotationType = dto.AnnotationType ?? "text";
        row.Role = dto.Role;
        row.Order = dto.Order;
        row.AnnotationServerId = dto.Annotation;
        row.AuthorUsername = dto.AnnotationUser;
        row.Transcription = dto.Transcription;
        row.Language = dto.Language;
        row.Translation = dto.Translation;
        row.Transcribed = dto.Transcribed ?? dto.Transcription is not null;
        row.Scratched = dto.Scratched ?? false;
        row.HasFile = dto.FileUrl is not null;
        row.CanEdit = dto.CanEdit ?? false;
        row.CanDelete = dto.CanDelete ?? false;
        row.CreatedAt = dto.CreatedAt ?? row.CreatedAt;
    }
}

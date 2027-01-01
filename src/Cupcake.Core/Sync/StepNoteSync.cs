using System.Globalization;
using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;

namespace Cupcake.Core.Sync;

internal sealed class StepNoteSync(SyncConnection connection) : NoteSync<CachedStepAnnotation>(connection)
{
    protected override string Path => "step-annotations/";

    protected override OutboxOperationType TranscriptOperation => OutboxOperationType.UpdateStepAnnotationTranscription;

    public Task PullAsync(CancellationToken cancellationToken) =>
        Connection.PullAsync<StepAnnotationDto>(Path, StoreAsync, cancellationToken);

    public async Task<IReadOnlyList<StepAnnotationDto>> RefreshSessionAsync(long sessionServerId, CancellationToken cancellationToken)
    {
        var dtos = await Connection.GetAllAsync<StepAnnotationDto>(Path, "session", sessionServerId, cancellationToken).ConfigureAwait(false);
        await Connection.SaveAsync(context => StoreAsync(context, dtos, cancellationToken), cancellationToken).ConfigureAwait(false);
        return dtos;
    }

    public async Task SendTextAsync(Guid clientId, CancellationToken cancellationToken)
    {
        using var context = Connection.Notebook.CreateContext();
        var row = await context.RequireAsync<CachedStepAnnotation>(clientId, cancellationToken).ConfigureAwait(false);
        if (row.ServerId is not null)
        {
            return;
        }

        var dto = await Connection.PostAsync<CreateStepAnnotationRequest, StepAnnotationDto>(
            Path,
            new CreateStepAnnotationRequest
            {
                Session = await context.RequireServerIdAsync<CachedSession>(row.SessionClientId, cancellationToken).ConfigureAwait(false),
                Step = await context.RequireServerIdAsync<CachedProtocolStep>(row.StepClientId, cancellationToken).ConfigureAwait(false),
                AnnotationData = new AnnotationDataRequest { AnnotationType = row.AnnotationType, Annotation = row.AnnotationText },
            },
            cancellationToken).ConfigureAwait(false);
        await SendScratchedAsync(dto.Id, row, cancellationToken).ConfigureAwait(false);
        await Connection.LinkAsync<CachedStepAnnotation>(
            clientId,
            dto.Id,
            linked =>
            {
                var scratched = linked.Scratched;
                Apply(linked, dto);
                linked.Scratched = scratched;
            },
            cancellationToken).ConfigureAwait(false);
    }

    public Task StoreAsync(NotebookContext context, StepAnnotationDto note, CancellationToken cancellationToken) =>
        StoreAsync(context, [note], cancellationToken);

    protected override bool IsScratched(CachedStepAnnotation row) => row.Scratched;

    protected override async Task<MultipartForm> UploadFormAsync(
        NotebookContext context, CachedStepAnnotation row, CancellationToken cancellationToken)
    {
        var session = await context.RequireServerIdAsync<CachedSession>(row.SessionClientId, cancellationToken).ConfigureAwait(false);
        var step = await context.RequireServerIdAsync<CachedProtocolStep>(row.StepClientId, cancellationToken).ConfigureAwait(false);
        return new MultipartForm()
            .AddField("session_id", session.ToString(CultureInfo.InvariantCulture))
            .AddField("step_id", step.ToString(CultureInfo.InvariantCulture));
    }

    protected override async Task<long> UploadAsync(MultipartForm form, CancellationToken cancellationToken)
    {
        var response = await Connection.Client.SendMultipartAsync<AnnotationChunkedUploadResponse>(
            "upload/step-annotation-chunks/", form, cancellationToken: cancellationToken).ConfigureAwait(false);
        return UploadedId(response.StepAnnotationId, response.Warning, response.Message);
    }

    protected override Task SendTranscriptAsync(long serverId, CachedStepAnnotation row, CancellationToken cancellationToken) =>
        Connection.PatchAsync<UpdateStepAnnotationTranscriptionRequest, StepAnnotationDto>(
            $"{Path}{serverId}/",
            new UpdateStepAnnotationTranscriptionRequest
            {
                Transcription = row.Transcription,
                Language = row.Language,
                Translation = row.Translation,
            },
            cancellationToken);

    private static async Task StoreAsync(NotebookContext context, IReadOnlyList<StepAnnotationDto> page, CancellationToken cancellationToken)
    {
        var sessions = await context.ClientIdsAsync<CachedSession>(page.Select(dto => dto.Session), cancellationToken).ConfigureAwait(false);
        var steps = await context.ClientIdsAsync<CachedProtocolStep>(page.Select(dto => dto.Step), cancellationToken).ConfigureAwait(false);
        var edited = await context.QueuedClientIdsAsync(
            OutboxOperationType.UpdateStepAnnotationTranscription, cancellationToken).ConfigureAwait(false);
        var known = page.Where(dto => sessions.ContainsKey(dto.Session) && steps.ContainsKey(dto.Step)).ToList();
        await context.UpsertLinkedAsync(
            known,
            dto => dto.Id,
            dto => new CachedStepAnnotation
            {
                SessionClientId = sessions[dto.Session],
                StepClientId = steps[dto.Step],
                AnnotationText = dto.AnnotationText,
            },
            (row, dto) =>
            {
                Apply(row, dto);
                row.SessionClientId = sessions[dto.Session];
                row.StepClientId = steps[dto.Step];
                if (!edited.Contains(row.ClientId))
                {
                    row.Transcription = dto.Transcription ?? row.Transcription;
                    row.Language = dto.Language ?? row.Language;
                    row.Translation = dto.Translation ?? row.Translation;
                }
            },
            cancellationToken).ConfigureAwait(false);
        await context.RecordAuthorsAsync(
            RecordAuthorKind.StepAnnotation,
            known,
            dto => (dto.Id, dto.AnnotationOwner, dto.AnnotationOwnerUsername),
            cancellationToken).ConfigureAwait(false);
    }

    private static void Apply(CachedStepAnnotation row, StepAnnotationDto dto)
    {
        row.AnnotationText = dto.AnnotationText;
        row.AnnotationType = dto.AnnotationType;
        row.Order = dto.Order;
        row.Scratched = dto.Scratched;
        row.CreatedAt = dto.CreatedAt;
    }
}

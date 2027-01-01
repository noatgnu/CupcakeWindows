using System.Globalization;
using System.Net;
using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Sync;

internal sealed class SessionNoteSync(SyncConnection connection) : NoteSync<CachedSessionAnnotation>(connection)
{
    protected override string Path => "session-annotations/";

    protected override OutboxOperationType TranscriptOperation => OutboxOperationType.UpdateSessionAnnotationTranscription;

    public async Task PullAsync(CancellationToken cancellationToken)
    {
        await Connection.PullAsync<SessionAnnotationDto>(Path, StoreAsync, cancellationToken).ConfigureAwait(false);
        foreach (var serverId in await NotesWithTablesAsync(cancellationToken).ConfigureAwait(false))
        {
            try
            {
                await RefreshTableAsync(serverId, cancellationToken).ConfigureAwait(false);
            }
            catch (ApiTransportException)
            {
                break;
            }
            catch (ApiException)
            {
            }
        }
    }

    public async Task<IReadOnlyList<SessionAnnotationDto>> RefreshSessionAsync(long sessionServerId, CancellationToken cancellationToken)
    {
        var dtos = await Connection.GetAllAsync<SessionAnnotationDto>(Path, "session", sessionServerId, cancellationToken).ConfigureAwait(false);
        await Connection.SaveAsync(context => StoreAsync(context, dtos, cancellationToken), cancellationToken).ConfigureAwait(false);
        return dtos;
    }

    public async Task SendTextAsync(Guid clientId, CancellationToken cancellationToken)
    {
        using var context = Connection.Notebook.CreateContext();
        var row = await context.RequireAsync<CachedSessionAnnotation>(clientId, cancellationToken).ConfigureAwait(false);
        if (row.ServerId is not null)
        {
            return;
        }

        var dto = await Connection.PostAsync<CreateSessionTextAnnotationRequest, SessionAnnotationDto>(
            Path,
            new CreateSessionTextAnnotationRequest
            {
                Session = await context.RequireServerIdAsync<CachedSession>(row.SessionClientId, cancellationToken).ConfigureAwait(false),
                Order = row.Order,
                AnnotationData = new CreateSessionTextAnnotationRequest.TextAnnotationData
                {
                    Annotation = row.AnnotationText,
                    AnnotationType = "text",
                    AutoTranscribe = false,
                },
            },
            cancellationToken).ConfigureAwait(false);
        await SendScratchedAsync(dto.Id, row, cancellationToken).ConfigureAwait(false);
        await Connection.LinkAsync<CachedSessionAnnotation>(clientId, dto.Id, _ => { }, cancellationToken).ConfigureAwait(false);
    }

    public async Task SendMetadataValueAsync(
        Guid clientId, SetSessionAnnotationMetadataValuePayload payload, CancellationToken cancellationToken)
    {
        var serverId = await ServerIdAsync(clientId, cancellationToken).ConfigureAwait(false);
        var column = await ServerColumnIdAsync(clientId, payload.ColumnName, cancellationToken).ConfigureAwait(false);
        if (column is null)
        {
            await RefreshTableAsync(serverId, cancellationToken).ConfigureAwait(false);
            column = await ServerColumnIdAsync(clientId, payload.ColumnName, cancellationToken).ConfigureAwait(false);
        }

        if (column is not { } columnId)
        {
            await Connection.PostAsync<AddSessionAnnotationColumnRequest, SessionAnnotationColumnAddedResponse>(
                $"{Path}{serverId}/add_metadata_column/",
                new AddSessionAnnotationColumnRequest { Name = payload.ColumnName, Value = payload.Value },
                cancellationToken).ConfigureAwait(false);
            await RefreshTableAsync(serverId, cancellationToken).ConfigureAwait(false);
            return;
        }

        await Connection.PatchAsync<SessionAnnotationColumnValueRequest, SessionAnnotationMessageResponse>(
            $"{Path}{serverId}/update_column_value/{columnId}/",
            new SessionAnnotationColumnValueRequest { Value = payload.Value },
            cancellationToken).ConfigureAwait(false);
        await Connection.SaveAsync(
            async context =>
            {
                if (await context.MetadataColumns.FindAsync([columnId], cancellationToken).ConfigureAwait(false) is { } saved)
                {
                    saved.Value = payload.Value;
                }
            },
            cancellationToken).ConfigureAwait(false);
    }

    protected override bool IsScratched(CachedSessionAnnotation row) => row.Scratched;

    protected override async Task<MultipartForm> UploadFormAsync(
        NotebookContext context, CachedSessionAnnotation row, CancellationToken cancellationToken)
    {
        var session = await context.RequireServerIdAsync<CachedSession>(row.SessionClientId, cancellationToken).ConfigureAwait(false);
        return new MultipartForm().AddField("session_id", session.ToString(CultureInfo.InvariantCulture));
    }

    protected override async Task<long> UploadAsync(MultipartForm form, CancellationToken cancellationToken)
    {
        var response = await Connection.Client.SendMultipartAsync<AnnotationChunkedUploadResponse>(
            "upload/session-annotation-chunks/", form, cancellationToken: cancellationToken).ConfigureAwait(false);
        return UploadedId(response.SessionAnnotationId, response.Warning, response.Message);
    }

    protected override Task SendTranscriptAsync(long serverId, CachedSessionAnnotation row, CancellationToken cancellationToken) =>
        Connection.PatchAsync<UpdateSessionAnnotationTranscriptionRequest, SessionAnnotationDto>(
            $"{Path}{serverId}/",
            new UpdateSessionAnnotationTranscriptionRequest
            {
                Transcription = row.Transcription,
                Language = row.Language,
                Translation = row.Translation,
            },
            cancellationToken);

    private static async Task StoreAsync(
        NotebookContext context, IReadOnlyList<SessionAnnotationDto> page, CancellationToken cancellationToken)
    {
        var sessions = await context.ClientIdsAsync<CachedSession>(page.Select(dto => dto.Session), cancellationToken).ConfigureAwait(false);
        var edited = await context.QueuedClientIdsAsync(
            OutboxOperationType.UpdateSessionAnnotationTranscription, cancellationToken).ConfigureAwait(false);
        var known = page.Where(dto => sessions.ContainsKey(dto.Session)).ToList();
        var tables = new List<(Guid Note, long Table, string? Name)>();
        await context.UpsertLinkedAsync(
            known,
            dto => dto.Id,
            dto => new CachedSessionAnnotation { SessionClientId = sessions[dto.Session], AnnotationText = dto.AnnotationText },
            (row, dto) =>
            {
                row.SessionClientId = sessions[dto.Session];
                row.AnnotationText = dto.AnnotationText;
                row.AnnotationType = dto.AnnotationType;
                row.Order = dto.Order;
                row.Scratched = dto.Scratched;
                row.CreatedAt = dto.CreatedAt;
                if (!edited.Contains(row.ClientId))
                {
                    row.Transcription = dto.Transcription;
                    row.Language = dto.Language;
                    row.Translation = dto.Translation;
                }

                if (dto.MetadataTableId is { } table)
                {
                    tables.Add((row.ClientId, table, dto.MetadataTableName));
                }
            },
            cancellationToken).ConfigureAwait(false);
        foreach (var (note, table, name) in tables)
        {
            await SessionAnnotationMetadata.LinkTableAsync(context, note, table, name, cancellationToken).ConfigureAwait(false);
        }

        await context.RecordAuthorsAsync(
            RecordAuthorKind.SessionAnnotation,
            known,
            dto => (dto.Id, dto.AnnotationOwner, dto.AnnotationOwnerUsername),
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<List<long>> NotesWithTablesAsync(CancellationToken cancellationToken)
    {
        using var context = Connection.Notebook.CreateContext();
        return await context.SessionAnnotations
            .Where(note => note.ServerId != null && context.SessionAnnotationMetadataLinks.Any(
                link => link.SessionAnnotationClientId == note.ClientId && link.MetadataTableServerId > 0))
            .OrderBy(note => note.ServerId)
            .Select(note => note.ServerId!.Value)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<long> ServerIdAsync(Guid clientId, CancellationToken cancellationToken)
    {
        using var context = Connection.Notebook.CreateContext();
        var row = await context.RequireAsync<CachedSessionAnnotation>(clientId, cancellationToken).ConfigureAwait(false);
        return row.ServerId ?? throw new ParentNotSyncedException();
    }

    private async Task<long?> ServerColumnIdAsync(Guid clientId, string columnName, CancellationToken cancellationToken)
    {
        using var context = Connection.Notebook.CreateContext();
        return await SessionAnnotationMetadata.ServerColumnIdAsync(context, clientId, columnName, cancellationToken).ConfigureAwait(false);
    }

    private async Task RefreshTableAsync(long serverId, CancellationToken cancellationToken)
    {
        MetadataTableDto table;
        try
        {
            table = await Connection.GetAsync<MetadataTableDto>($"{Path}{serverId}/metadata_table/", cancellationToken).ConfigureAwait(false);
        }
        catch (ApiHttpException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            return;
        }

        await Connection.SaveAsync(
            async context =>
            {
                var note = await context.SessionAnnotations
                    .FirstOrDefaultAsync(row => row.ServerId == serverId, cancellationToken)
                    .ConfigureAwait(false);
                if (note is not null)
                {
                    await SessionAnnotationMetadata.AdoptTableAsync(context, note.ClientId, table, cancellationToken).ConfigureAwait(false);
                }
            },
            cancellationToken).ConfigureAwait(false);
    }
}

using System.Net;
using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Sync;

internal sealed class TranscriptionTermSync(SyncConnection connection)
{
    private const string Path = "transcription-terms/";

    public async Task PullAsync(CancellationToken cancellationToken)
    {
        var terms = await connection.Client.GetAllAsync<TranscriptionTermDto>(Path, cancellationToken: cancellationToken).ConfigureAwait(false);
        await connection.SaveAsync(context => ReplaceAsync(context, terms, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    public async Task SendAsync(Guid clientId, CancellationToken cancellationToken)
    {
        using var context = connection.Notebook.CreateContext();
        var row = await context.TranscriptionTerms.FindAsync([clientId], cancellationToken).ConfigureAwait(false);
        if (row is null or { ServerId: not null } or { PendingDeletion: true })
        {
            return;
        }

        var dto = await connection.PostAsync<CreateTranscriptionTermRequest, TranscriptionTermDto>(
            Path,
            new CreateTranscriptionTermRequest
            {
                Text = row.Text,
                SpokenForm = row.SpokenForm,
                Scope = Name(row.Scope),
                Project = row.Scope == TranscriptionTermScope.Project
                    ? row.ProjectServerId ?? await context.RequireParentAsync<CachedProject>(row.ProjectClientId, cancellationToken).ConfigureAwait(false)
                    : null,
                Protocol = row.Scope == TranscriptionTermScope.Protocol
                    ? row.ProtocolServerId ?? await context.RequireParentAsync<CachedProtocol>(row.ProtocolClientId, cancellationToken).ConfigureAwait(false)
                    : null,
            },
            cancellationToken).ConfigureAwait(false);
        await StoreSentAsync(row, dto, cancellationToken).ConfigureAwait(false);
    }

    public async Task SendEditAsync(Guid clientId, CancellationToken cancellationToken)
    {
        using var context = connection.Notebook.CreateContext();
        var row = await context.TranscriptionTerms.FindAsync([clientId], cancellationToken).ConfigureAwait(false);
        if (row is not { ServerId: { } serverId, PendingUpdate: true, PendingDeletion: false })
        {
            return;
        }

        var dto = await connection.PatchAsync<UpdateTranscriptionTermRequest, TranscriptionTermDto>(
            $"{Path}{serverId}/",
            new UpdateTranscriptionTermRequest { Text = row.Text, SpokenForm = row.SpokenForm },
            cancellationToken).ConfigureAwait(false);
        await StoreSentAsync(row, dto, cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteAsync(long serverId, CancellationToken cancellationToken)
    {
        try
        {
            await connection.DeleteAsync($"{Path}{serverId}/", cancellationToken).ConfigureAwait(false);
        }
        catch (ApiHttpException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
        }

        await connection.RemoveLinkedAsync<CachedTranscriptionTerm>(serverId, cancellationToken).ConfigureAwait(false);
    }

    private static string Name(TranscriptionTermScope scope) => scope switch
    {
        TranscriptionTermScope.Project => "project",
        TranscriptionTermScope.Protocol => "protocol",
        _ => "global",
    };

    private static TranscriptionTermScope Scope(string name) => name switch
    {
        "project" => TranscriptionTermScope.Project,
        "protocol" => TranscriptionTermScope.Protocol,
        _ => TranscriptionTermScope.Global,
    };

    private static async Task ReplaceAsync(
        NotebookContext context, IReadOnlyList<TranscriptionTermDto> terms, CancellationToken cancellationToken)
    {
        var projects = await context.ClientIdsAsync<CachedProject>(
            terms.Select(dto => dto.Project).OfType<long>(), cancellationToken).ConfigureAwait(false);
        var protocols = await context.ClientIdsAsync<CachedProtocol>(
            terms.Select(dto => dto.Protocol).OfType<long>(), cancellationToken).ConfigureAwait(false);
        var ids = terms.Select(dto => dto.Id).ToHashSet();
        var synced = await context.TranscriptionTerms
            .Where(term => term.ServerId != null && !term.PendingDeletion && !term.PendingUpdate)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        context.RemoveRange(synced.Where(term => !ids.Contains(term.ServerId!.Value)));
        await context.UpsertLinkedAsync(
            terms,
            dto => dto.Id,
            dto => new CachedTranscriptionTerm { Text = dto.Text, CreatedAt = ApiDate.Parse(dto.CreatedAt) ?? DateTimeOffset.UtcNow },
            (row, dto) =>
            {
                if (row.PendingDeletion || row.PendingUpdate)
                {
                    return;
                }

                row.Text = dto.Text;
                row.SpokenForm = dto.SpokenForm ?? "";
                row.Scope = Scope(dto.Scope);
                row.ProjectServerId = dto.Project;
                row.ProjectClientId = dto.Project is { } project && projects.TryGetValue(project, out var projectClient)
                    ? projectClient
                    : row.ProjectClientId;
                row.ProtocolServerId = dto.Protocol;
                row.ProtocolClientId = dto.Protocol is { } protocol && protocols.TryGetValue(protocol, out var protocolClient)
                    ? protocolClient
                    : row.ProtocolClientId;
                row.CanEdit = dto.CanEdit ?? true;
            },
            cancellationToken).ConfigureAwait(false);
    }

    private Task StoreSentAsync(CachedTranscriptionTerm sent, TranscriptionTermDto dto, CancellationToken cancellationToken) =>
        connection.SaveAsync(
            async context =>
            {
                if (await context.TranscriptionTerms.FindAsync([sent.ClientId], cancellationToken).ConfigureAwait(false) is not { } row)
                {
                    return;
                }

                await context.LinkAsync(row, dto.Id, cancellationToken).ConfigureAwait(false);
                row.ProjectServerId = dto.Project;
                row.ProtocolServerId = dto.Protocol;
                row.CanEdit = dto.CanEdit ?? true;
                if (row.Text == sent.Text && row.SpokenForm == sent.SpokenForm)
                {
                    row.Text = dto.Text;
                    row.SpokenForm = dto.SpokenForm ?? "";
                    row.PendingUpdate = false;
                }
            },
            cancellationToken);
}

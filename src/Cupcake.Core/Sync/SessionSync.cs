using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Sync;

internal sealed class SessionSync(SyncConnection connection)
{
    public Task PullAsync(CancellationToken cancellationToken) =>
        connection.PullAsync<SessionDto>("sessions/", StoreAsync, cancellationToken);

    public async Task RefreshVariationsAsync(long sessionServerId, CancellationToken cancellationToken)
    {
        var known = await connection.ReadAsync(context => context.StepVariations
            .Where(row => row.SessionServerId == sessionServerId)
            .Select(row => row.ServerId)
            .ToListAsync(cancellationToken)).ConfigureAwait(false);
        var variations = await connection.GetAllAsync<StepVariationDto>("step-variations/", "session", sessionServerId, cancellationToken)
            .ConfigureAwait(false);
        var gone = known.Except(variations.Select(dto => dto.Id)).ToList();
        await connection.SaveAsync(
            async context =>
            {
                context.RemoveRange(await context.StepVariations
                    .Where(row => gone.Contains(row.ServerId)).ToListAsync(cancellationToken).ConfigureAwait(false));
                await StoreVariationsAsync(context, variations, cancellationToken).ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(false);
    }

    public static Task StoreVariationsAsync(
        NotebookContext context, IReadOnlyList<StepVariationDto> variations, CancellationToken cancellationToken) =>
        context.UpsertKeyedAsync(
            variations,
            dto => dto.Id,
            dto => new CachedStepVariation
            {
                ServerId = dto.Id,
                StepServerId = dto.Step,
                VariationDescription = dto.VariationDescription,
                VariationDuration = dto.VariationDuration,
            },
            (row, dto) =>
            {
                row.StepServerId = dto.Step;
                row.SessionServerId = dto.Session;
                row.VariationDescription = dto.VariationDescription;
                row.VariationDuration = dto.VariationDuration;
            },
            cancellationToken);

    public async Task UpdateAsync<TRequest>(Guid clientId, TRequest request, CancellationToken cancellationToken)
    {
        var serverId = await connection.ReadAsync(context => context.RequireServerIdAsync<CachedSession>(clientId, cancellationToken))
            .ConfigureAwait(false);
        var dto = await connection.PatchAsync<TRequest, SessionDto>($"sessions/{serverId}/", request, cancellationToken)
            .ConfigureAwait(false);
        await connection.LinkAsync<CachedSession>(clientId, dto.Id, row => Apply(row, dto), cancellationToken).ConfigureAwait(false);
    }

    public async Task SendAsync(Guid clientId, CancellationToken cancellationToken)
    {
        using var context = connection.Notebook.CreateContext();
        var row = await context.RequireAsync<CachedSession>(clientId, cancellationToken).ConfigureAwait(false);
        if (row.ServerId is not null)
        {
            return;
        }

        var protocols = new List<long>();
        foreach (var protocol in row.ProtocolClientIds)
        {
            protocols.Add(await context.RequireServerIdAsync<CachedProtocol>(protocol, cancellationToken).ConfigureAwait(false));
        }

        var dto = await connection.PostAsync<CreateSessionRequest, SessionDto>(
            "sessions/",
            new CreateSessionRequest
            {
                Name = row.Name ?? "",
                Enabled = row.Enabled,
                Protocols = protocols,
                Projects = row.ProjectServerIds,
            },
            cancellationToken).ConfigureAwait(false);
        await connection.SaveAsync(
            async save =>
            {
                var linked = await save.RequireAsync<CachedSession>(clientId, cancellationToken).ConfigureAwait(false);
                await save.LinkAsync(linked, dto.Id, cancellationToken).ConfigureAwait(false);
                Apply(linked, dto);
                var resolved = await ProtocolClientIdsAsync(save, dto.Protocols, cancellationToken).ConfigureAwait(false);
                if (resolved.Count > 0)
                {
                    linked.ProtocolClientIds = resolved;
                }
            },
            cancellationToken).ConfigureAwait(false);
    }

    private static async Task StoreAsync(NotebookContext context, IReadOnlyList<SessionDto> page, CancellationToken cancellationToken)
    {
        var protocols = await context.ClientIdsAsync<CachedProtocol>(page.SelectMany(dto => dto.Protocols), cancellationToken).ConfigureAwait(false);
        await context.UpsertLinkedAsync(
            page,
            dto => dto.Id,
            dto => new CachedSession
            {
                Enabled = dto.Enabled,
                Status = dto.Status ?? "draft",
                CreatedAt = ApiDate.Parse(dto.CreatedAt) ?? DateTimeOffset.UtcNow,
            },
            (row, dto) =>
            {
                Apply(row, dto);
                if (row.ProtocolClientIds.Count == 0)
                {
                    row.ProtocolClientIds = [.. dto.Protocols.Where(protocols.ContainsKey).Select(id => protocols[id])];
                }
            },
            cancellationToken).ConfigureAwait(false);
        await context.RecordAuthorsAsync(
            RecordAuthorKind.Session, page, dto => (dto.Id, dto.Owner, dto.OwnerUsername), cancellationToken).ConfigureAwait(false);
    }

    private static async Task<List<Guid>> ProtocolClientIdsAsync(
        NotebookContext context, IReadOnlyList<long> serverIds, CancellationToken cancellationToken)
    {
        var known = await context.ClientIdsAsync<CachedProtocol>(serverIds, cancellationToken).ConfigureAwait(false);
        return [.. serverIds.Where(known.ContainsKey).Select(id => known[id])];
    }

    private static void Apply(CachedSession row, SessionDto dto)
    {
        row.UniqueId = dto.UniqueId;
        row.Name = dto.Name;
        row.Enabled = dto.Enabled;
        row.IsRunning = dto.IsRunning;
        row.Status = dto.Status ?? row.Status;
        row.ProjectServerIds = dto.Projects is null ? row.ProjectServerIds : [.. dto.Projects];
        row.ProtocolServerIds = [.. dto.Protocols];
        row.OwnerServerId = dto.Owner;
        row.EditorServerIds = [.. dto.Editors];
        row.ViewerServerIds = [.. dto.Viewers];
    }
}

using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;

namespace Cupcake.Core.Sync;

internal sealed class InstrumentJobSync(SyncConnection connection)
{
    public Task PullAsync(CancellationToken cancellationToken) =>
        connection.PullAsync<InstrumentJobDto>("instrument-jobs/", StoreAsync, cancellationToken);

    public async Task SendAsync(Guid clientId, CancellationToken cancellationToken)
    {
        using var context = connection.Notebook.CreateContext();
        var row = await context.RequireAsync<CachedInstrumentJob>(clientId, cancellationToken).ConfigureAwait(false);
        if (row.ServerId is not null)
        {
            return;
        }

        var dto = await connection.PostAsync<CreateInstrumentJobRequest, InstrumentJobDto>(
            "instrument-jobs/",
            new CreateInstrumentJobRequest
            {
                JobType = row.JobType,
                JobName = row.JobName,
                Project = row.ProjectClientId is { } project
                    ? await context.RequireServerIdAsync<CachedProject>(project, cancellationToken).ConfigureAwait(false)
                    : null,
            },
            cancellationToken).ConfigureAwait(false);
        await connection.SaveAsync(
            async save =>
            {
                var linked = await save.RequireAsync<CachedInstrumentJob>(clientId, cancellationToken).ConfigureAwait(false);
                await save.LinkAsync(linked, dto.Id, cancellationToken).ConfigureAwait(false);
                Apply(linked, dto, await ProjectClientIdsAsync(save, [dto], cancellationToken).ConfigureAwait(false));
            },
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<InstrumentJobDto> RefreshAsync(long serverId, CancellationToken cancellationToken)
    {
        var dto = await connection.GetAsync<InstrumentJobDto>($"instrument-jobs/{serverId}/", cancellationToken).ConfigureAwait(false);
        await connection.SaveAsync(save => StoreAsync(save, [dto], cancellationToken), cancellationToken).ConfigureAwait(false);
        return dto;
    }

    public Task AttachTableAsync(long serverId, long tableServerId, CancellationToken cancellationToken) =>
        PatchAsync(serverId, new AttachMetadataTableRequest { MetadataTable = tableServerId }, cancellationToken);

    public async Task PatchAsync<TBody>(long serverId, TBody body, CancellationToken cancellationToken)
    {
        var dto = await connection.PatchAsync<TBody, InstrumentJobDto>($"instrument-jobs/{serverId}/", body, cancellationToken)
            .ConfigureAwait(false);
        await connection.SaveAsync(save => StoreAsync(save, [dto], cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    public async Task ActAsync(long serverId, string action, CancellationToken cancellationToken)
    {
        var reply = await connection.PostAsync<EmptyRequest, InstrumentJobActionResponse>(
            $"instrument-jobs/{serverId}/{action}/", new EmptyRequest(), cancellationToken).ConfigureAwait(false);
        await connection.SaveAsync(save => StoreAsync(save, [reply.Job], cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    private static async Task StoreAsync(NotebookContext context, IReadOnlyList<InstrumentJobDto> page, CancellationToken cancellationToken)
    {
        var projects = await ProjectClientIdsAsync(context, page, cancellationToken).ConfigureAwait(false);
        await context.UpsertLinkedAsync(
            page,
            dto => dto.Id,
            dto => new CachedInstrumentJob { CreatedAt = ApiDate.Parse(dto.CreatedAt) ?? DateTimeOffset.UtcNow },
            (row, dto) => Apply(row, dto, projects),
            cancellationToken).ConfigureAwait(false);
    }

    private static Task<Dictionary<long, Guid>> ProjectClientIdsAsync(
        NotebookContext context, IReadOnlyList<InstrumentJobDto> page, CancellationToken cancellationToken) =>
        context.ClientIdsAsync<CachedProject>(page.Select(dto => dto.Project).OfType<long>(), cancellationToken);

    private static void Apply(CachedInstrumentJob row, InstrumentJobDto dto, Dictionary<long, Guid> projects)
    {
        row.JobName = dto.JobName;
        row.JobType = dto.JobType;
        row.Status = dto.Status;
        row.ProjectClientId = dto.Project is { } project && projects.TryGetValue(project, out var client) ? client : null;
        row.InstrumentServerId = dto.Instrument;
        row.SubmittedAt = dto.SubmittedAt;
        row.CompletedAt = dto.CompletedAt;
        row.MetadataTableServerId = dto.MetadataTable;
        row.LabGroupServerId = dto.LabGroup;
        row.StaffServerIds = [.. dto.Staff];
        row.StaffUsernames = [.. dto.StaffUsernames];
        row.CanEditStaffOnlyColumns = dto.CanEditStaffOnlyColumns;
        row.Funder = dto.Funder;
        row.CostCenter = dto.CostCenter;
        row.UpdatedAt = ApiDate.Parse(dto.UpdatedAt) ?? row.UpdatedAt;
        row.OwnerServerId = dto.User;
        row.OwnerUsername = dto.UserUsername;
    }
}

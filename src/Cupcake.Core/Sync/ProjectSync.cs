using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;

namespace Cupcake.Core.Sync;

internal sealed class ProjectSync(SyncConnection connection)
{
    public Task PullAsync(CancellationToken cancellationToken) =>
        connection.PullTrackedAsync<CachedProject, ProjectDto>("projects/", dto => dto.Id, StoreAsync, cancellationToken);

    public async Task SendAsync(Guid clientId, CancellationToken cancellationToken)
    {
        using var context = connection.Notebook.CreateContext();
        var row = await context.RequireAsync<CachedProject>(clientId, cancellationToken).ConfigureAwait(false);
        if (row.ServerId is not null)
        {
            return;
        }

        var dto = await connection.PostAsync<CreateProjectRequest, ProjectDto>(
            "projects/",
            new CreateProjectRequest { ProjectName = row.ProjectName, ProjectDescription = row.ProjectDescription },
            cancellationToken).ConfigureAwait(false);
        await connection.LinkAsync<CachedProject>(clientId, dto.Id, linked => Apply(linked, dto), cancellationToken).ConfigureAwait(false);
    }

    public async Task UpdateAsync(long serverId, UpdateProjectRequest request, CancellationToken cancellationToken)
    {
        var dto = await connection.PatchAsync<UpdateProjectRequest, ProjectDto>($"projects/{serverId}/", request, cancellationToken)
            .ConfigureAwait(false);
        await connection.SaveAsync(context => StoreAsync(context, [dto], cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    private static Task StoreAsync(NotebookContext context, IReadOnlyList<ProjectDto> page, CancellationToken cancellationToken) =>
        context.UpsertLinkedAsync(
            page,
            dto => dto.Id,
            dto => new CachedProject
            {
                ProjectName = dto.ProjectName,
                CreatedAt = ApiDate.Parse(dto.CreatedAt) ?? DateTimeOffset.UtcNow,
            },
            Apply,
            cancellationToken);

    private static void Apply(CachedProject row, ProjectDto dto)
    {
        row.ProjectName = dto.ProjectName;
        row.ProjectDescription = dto.ProjectDescription;
        row.UpdatedAt = ApiDate.Parse(dto.UpdatedAt) ?? row.UpdatedAt;
        row.MissingSince = null;
    }
}

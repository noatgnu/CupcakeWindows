using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Sync;

internal sealed class ReferenceSync(SyncConnection connection)
{
    public async Task PullLabGroupsAsync(CancellationToken cancellationToken)
    {
        var gone = await connection.ReadAsync(
            context => context.LabGroups.Select(row => row.ServerId).ToHashSetAsync(cancellationToken)).ConfigureAwait(false);
        await connection.PullAsync<LabGroupDto>(
            "lab-groups/my_groups/",
            (context, page, token) =>
            {
                gone.ExceptWith(page.Select(dto => dto.Id));
                return StoreLabGroupsAsync(context, page, token);
            },
            cancellationToken).ConfigureAwait(false);
        if (gone.Count > 0)
        {
            await connection.SaveAsync(context => RemoveLabGroupsAsync(context, gone, cancellationToken), cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<LabGroupDto> RefreshLabGroupAsync(long id, CancellationToken cancellationToken)
    {
        var group = await connection.GetAsync<LabGroupDto>($"lab-groups/{id}/", cancellationToken).ConfigureAwait(false);
        await StoreLabGroupAsync(group, cancellationToken).ConfigureAwait(false);
        return group;
    }

    public Task StoreLabGroupAsync(LabGroupDto group, CancellationToken cancellationToken) =>
        connection.SaveAsync(context => StoreLabGroupsAsync(context, [group], cancellationToken), cancellationToken);

    public Task RemoveLabGroupAsync(long id, CancellationToken cancellationToken) =>
        connection.SaveAsync(context => RemoveLabGroupsAsync(context, new HashSet<long> { id }, cancellationToken), cancellationToken);

    public Task<IReadOnlyList<UserDto>> MembersAsync(long id, CancellationToken cancellationToken) =>
        connection.Client.GetAllAsync<UserDto>($"lab-groups/{id}/members/", [new("direct_only", "true")], cancellationToken: cancellationToken);

    public Task<IReadOnlyList<LabGroupInvitationDto>> PendingInvitationsAsync(long id, CancellationToken cancellationToken) =>
        connection.Client.GetAllAsync<LabGroupInvitationDto>(
            "lab-group-invitations/", [SyncConnection.Filter("lab_group", id), new("status", "pending")], cancellationToken: cancellationToken);

    private static async Task RemoveLabGroupsAsync(NotebookContext context, HashSet<long> ids, CancellationToken cancellationToken) =>
        context.RemoveRange(await context.LabGroups.Where(row => ids.Contains(row.ServerId)).ToListAsync(cancellationToken).ConfigureAwait(false));

    public Task PullTableTemplatesAsync(CancellationToken cancellationToken) =>
        connection.PullAsync<MetadataTableTemplateDto>("metadata-table-templates/", StoreTableTemplatesAsync, cancellationToken);

    private static Task StoreLabGroupsAsync(NotebookContext context, IReadOnlyList<LabGroupDto> page, CancellationToken cancellationToken) =>
        context.UpsertKeyedAsync(
            page,
            dto => dto.Id,
            dto => new CachedLabGroup
            {
                ServerId = dto.Id,
                Name = dto.Name,
                CreatedAt = ApiDate.Parse(dto.CreatedAt) ?? DateTimeOffset.UtcNow,
            },
            (row, dto) =>
            {
                row.Name = dto.Name;
                row.GroupDescription = dto.Description;
                row.ParentGroupServerId = dto.ParentGroup;
                row.FullPathNames = [.. dto.FullPath.Select(segment => segment.Name)];
                row.CreatorServerId = dto.Creator;
                row.CreatorName = dto.CreatorName;
                row.IsActive = dto.IsActive;
                row.AllowMemberInvites = dto.AllowMemberInvites;
                row.AllowProcessJobs = dto.AllowProcessJobs;
                row.MemberCount = dto.MemberCount;
                row.SubGroupsCount = dto.SubGroupsCount;
                row.IsCreator = dto.IsCreator;
                row.IsMember = dto.IsMember;
                row.CanInvite = dto.CanInvite;
                row.CanManage = dto.CanManage;
                row.CanProcessJobs = dto.CanProcessJobs;
                row.UpdatedAt = ApiDate.Parse(dto.UpdatedAt) ?? row.UpdatedAt;
            },
            cancellationToken);

    private static Task StoreTableTemplatesAsync(
        NotebookContext context, IReadOnlyList<MetadataTableTemplateDto> page, CancellationToken cancellationToken) =>
        context.UpsertKeyedAsync(
            page,
            dto => dto.Id,
            dto => new CachedMetadataTableTemplate
            {
                ServerId = dto.Id,
                Name = dto.Name,
                CreatedAt = ApiDate.Parse(dto.CreatedAt) ?? DateTimeOffset.UtcNow,
            },
            (row, dto) =>
            {
                row.Name = dto.Name;
                row.TemplateDescription = dto.Description;
                row.OwnerUsername = dto.OwnerUsername;
                row.Visibility = dto.Visibility;
                row.IsDefault = dto.IsDefault;
                row.ColumnCount = dto.ColumnCount;
                row.LabGroupServerId = dto.LabGroup;
                row.CanEdit = dto.CanEdit;
                row.CanDelete = dto.CanDelete;
                row.SchemaNames = [.. dto.SchemaNames];
                row.UpdatedAt = ApiDate.Parse(dto.UpdatedAt) ?? row.UpdatedAt;
            },
            cancellationToken);
}

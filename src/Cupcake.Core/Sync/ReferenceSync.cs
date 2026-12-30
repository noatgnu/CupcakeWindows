using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;

namespace Cupcake.Core.Sync;

internal sealed class ReferenceSync(SyncConnection connection)
{
    public Task PullLabGroupsAsync(CancellationToken cancellationToken) =>
        connection.PullAsync<LabGroupDto>("lab-groups/my_groups/", StoreLabGroupsAsync, cancellationToken);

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

using Cupcake.Core.Editing;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;

namespace Cupcake.Core.Browsing.Records;

internal sealed class LabGroupPermissionsPage(BrowseSource source, long groupId) : NotebookPage(source)
{
    private IReadOnlyList<UserDto>? members;
    private Dictionary<long, LabGroupPermissionDto> permissions = [];

    public override Task RefreshAsync(DetailChoices choices, bool includesNotes, CancellationToken cancellationToken = default) =>
        Source.OnServerAsync(
            async (connection, services, running) =>
            {
                permissions = (await connection.GetAllAsync<LabGroupPermissionDto>("lab-group-permissions/", "lab_group", groupId, running)
                    .ConfigureAwait(false)).ToDictionary(permission => permission.User);
                members = await services.References.MembersAsync(groupId, running).ConfigureAwait(false);
            },
            cancellationToken);

    private protected override Task<DetailPage?> ReadAsync(
        NotebookContext context, Viewer viewer, DetailChoices choices, CancellationToken cancellationToken) =>
        Task.FromResult<DetailPage?>(new DetailPage(
            "Manage Permissions",
            [
                new DetailSection("Members", [
                    .. (members ?? []).Select(member => new EntryItem(member.Username, Summary(permissions.GetValueOrDefault(member.Id)))
                    {
                        Edits =
                        [
                            new EditOption("Change", new RecordEdit.EditLabGroupPermission(groupId, member.Id, member.Username)) { IsPrimary = true },
                        ],
                    }),
                ])
                {
                    EmptyMessage = members is not null ? "This lab group has no direct members."
                        : "Permissions are shown when Cupcake can reach the server.",
                },
            ]));

    private static string Summary(LabGroupPermissionDto? permission)
    {
        (string Name, bool IsAllowed)[] rights =
        [
            ("View", permission?.CanView == true), ("Invite", permission?.CanInvite == true),
            ("Manage", permission?.CanManage == true), ("Process jobs", permission?.CanProcessJobs == true),
        ];
        var allowed = string.Join(", ", rights.Where(right => right.IsAllowed).Select(right => right.Name));
        return allowed.Length > 0 ? allowed : "No permissions";
    }
}

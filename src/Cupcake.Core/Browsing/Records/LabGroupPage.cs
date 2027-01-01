using System.Globalization;
using Cupcake.Core.Editing;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Browsing.Records;

internal sealed class LabGroupPage(BrowseSource source, long groupId) : NotebookPage(source)
{
    private IReadOnlyList<UserDto>? members;
    private IReadOnlyList<LabGroupInvitationDto> invitations = [];

    public override Task RefreshAsync(DetailChoices choices, bool includesNotes, CancellationToken cancellationToken = default) =>
        Source.OnServerAsync(
            async (_, services, running) =>
            {
                var group = await services.References.RefreshLabGroupAsync(groupId, running).ConfigureAwait(false);
                members = await services.References.MembersAsync(groupId, running).ConfigureAwait(false);
                invitations = group.CanManage ? await services.References.PendingInvitationsAsync(groupId, running).ConfigureAwait(false) : [];
            },
            cancellationToken);

    private protected override async Task<DetailPage?> ReadAsync(
        NotebookContext context, Viewer viewer, DetailChoices choices, CancellationToken cancellationToken)
    {
        if (await context.LabGroups.FirstOrDefaultAsync(row => row.ServerId == groupId, cancellationToken).ConfigureAwait(false) is not { } group)
        {
            return null;
        }

        return new DetailPage(
            group.Name,
            [
                new DetailSection("Details", [
                    .. LabGroupsPage.PathOf(group) is var path && path != group.Name ? [new FieldItem("Path", path)] : Array.Empty<DetailItem>(),
                    .. string.IsNullOrWhiteSpace(group.GroupDescription) ? [] : new[] { new FieldItem("Description", group.GroupDescription) },
                    new FieldItem("Members", group.MemberCount.ToString(CultureInfo.InvariantCulture)),
                    new FieldItem("Sub-groups", group.SubGroupsCount.ToString(CultureInfo.InvariantCulture)),
                    new FieldItem("Allows member invites", YesOrNo(group.AllowMemberInvites)),
                    new FieldItem("Allows job processing", YesOrNo(group.AllowProcessJobs)),
                ]),
                new DetailSection("Members", [.. (members ?? []).Select(member => Member(group, member))])
                {
                    EmptyMessage = members is not null ? "No direct members found."
                        : "Members are shown when Cupcake can reach the server.",
                    Edits =
                    [
                        .. group.CanInvite
                            ? [new EditOption("Invite Member", new RecordEdit.InviteToLabGroup(groupId)) { IsPrimary = true }]
                            : Array.Empty<EditOption>(),
                        .. viewer.IsStaff
                            ? [new EditOption("Add Member", new RecordEdit.AddLabGroupMembers(groupId)) { IsPrimary = true }]
                            : Array.Empty<EditOption>(),
                    ],
                },
                .. group.CanManage && invitations.Count > 0
                    ? [new DetailSection("Pending Invitations", [.. invitations.Select(Invitation)])]
                    : Array.Empty<DetailSection>(),
            ])
        {
            Edits =
            [
                .. group.CanManage
                    ?
                    [
                        new EditOption("Edit", new RecordEdit.EditLabGroup(groupId)) { IsPrimary = true },
                        new EditOption("Manage Permissions", new RecordEdit.OpenLabGroupPermissions(groupId)) { IsPrimary = true },
                    ]
                    : Array.Empty<EditOption>(),
                .. !group.IsCreator && group.IsMember
                    ? [new EditOption("Leave Lab Group", new RecordEdit.LeaveLabGroup(groupId, group.Name)) { IsDestructive = true }]
                    : Array.Empty<EditOption>(),
            ],
        };
    }

    private static string YesOrNo(bool value) => value ? "Yes" : "No";

    private static EntryItem Member(CachedLabGroup group, UserDto member)
    {
        var isCreator = member.Id == group.CreatorServerId;
        return new EntryItem(member.Username, isCreator ? "Creator" : "")
        {
            Edits = group.CanManage && !isCreator
                ?
                [
                    new EditOption("Remove", new RecordEdit.RemoveLabGroupMember(group.ServerId, member.Id, member.Username)) { IsDestructive = true },
                ]
                : [],
        };
    }

    private static EntryItem Invitation(LabGroupInvitationDto invitation) => new(invitation.InvitedEmail, $"Invited by {invitation.InviterName}")
    {
        Edits =
        [
            new EditOption("Cancel Invite", new RecordEdit.CancelLabGroupInvitation(invitation.Id, invitation.InvitedEmail)) { IsDestructive = true },
        ],
    };
}

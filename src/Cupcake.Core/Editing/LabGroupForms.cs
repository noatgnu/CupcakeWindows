using System.Globalization;
using Cupcake.Core.Browsing;
using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Editing;

internal sealed class LabGroupForms(BrowseSource source)
{
    private const string Groups = "lab-groups/";
    private const string Permissions = "lab-group-permissions/";
    private const string Invitations = "lab-group-invitations/";
    private const string Name = "name";
    private const string Description = "description";
    private const string Invites = "memberInvites";
    private const string Jobs = "processJobs";
    private const string Email = "email";
    private const string Message = "message";
    private const string People = "people";
    private const string View = "view";
    private const string Invite = "invite";
    private const string Manage = "manage";

    public EditForm New() => Details("New Lab Group", null);

    public async Task<EditForm> EditAsync(long groupId, CancellationToken cancellationToken) => Details(
        "Edit Lab Group",
        await source.ReadAsync(
            (context, _) => context.LabGroups.FirstOrDefaultAsync(row => row.ServerId == groupId, cancellationToken), cancellationToken).ConfigureAwait(false)
            ?? throw new SyncException("This lab group isn't on this computer."));

    public EditForm InviteMember(long groupId) => new()
    {
        Title = "Invite Member",
        SubmitLabel = "Invite",
        Fields =
        [
            new TextField(Email, "Email") { IsRequired = true },
            new TextField(Message, "Message (optional)") { IsMultiline = true },
        ],
        Submit = (values, token) => ChangeAsync(
            (connection, _, running) => connection.PostAsync<CreateLabGroupInvitationRequest, LabGroupInvitationDto>(
                $"{Groups}{groupId}/invite_user/",
                new CreateLabGroupInvitationRequest
                {
                    InvitedEmail = values.Text(Email), Message = values.Text(Message) is { Length: > 0 } message ? message : null,
                },
                running),
            token),
    };

    public async Task<EditForm> AddMembersAsync(long groupId, CancellationToken cancellationToken)
    {
        IReadOnlyList<UserDto> members = [];
        await source.OnServerAsync(
            async (_, services, running) => members = await services.References.MembersAsync(groupId, running).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
        var known = members.Select(member => member.Id.ToString(CultureInfo.InvariantCulture)).ToHashSet();
        var directory = PeopleDirectory.For(source);
        return new EditForm
        {
            Title = "Add Member",
            Message = "People you add join straight away, without an invitation.",
            SubmitLabel = "Add",
            Fields =
            [
                new PeopleField(People, "People", [])
                {
                    IsRequired = true,
                    Search = async (search, token) =>
                        [.. (await directory(search, token).ConfigureAwait(false)).Where(person => !known.Contains(person.Id))],
                },
            ],
            Check = values => values.Chosen(People).Count == 0 ? "Choose at least one person." : null,
            Submit = (values, token) => ChangeAsync(
                async (connection, _, running) =>
                {
                    foreach (var person in LabGroupOptions.ServerIds(values.Chosen(People)).Where(person => !known.Contains(Text(person))))
                    {
                        await connection.PostAsync<AddLabGroupMemberRequest, AddLabGroupMemberResponse>(
                            $"{Groups}{groupId}/add_member/", new AddLabGroupMemberRequest { UserId = person }, running).ConfigureAwait(false);
                        known.Add(Text(person));
                    }
                },
                token),
        };
    }

    public EditForm RemoveMember(RecordEdit.RemoveLabGroupMember edit) => new()
    {
        Title = "Remove Member?",
        Message = $"{edit.Person} loses access to what this lab group shares.",
        SubmitLabel = "Remove",
        IsDestructive = true,
        Submit = (_, token) => ChangeAsync(
            (connection, _, running) => connection.PostAsync<RemoveLabGroupMemberRequest, AddLabGroupMemberResponse>(
                $"{Groups}{edit.GroupId}/remove_member/", new RemoveLabGroupMemberRequest { UserId = edit.UserId }, running),
            token),
    };

    public EditForm Leave(RecordEdit.LeaveLabGroup edit) => new()
    {
        Title = "Leave Lab Group?",
        Message = $"You lose access to what “{edit.Name}” shares. Someone has to invite you before you can join it again.",
        SubmitLabel = "Leave",
        IsDestructive = true,
        Submit = async (_, token) =>
        {
            await source.OnServerAsync(
                async (connection, services, running) =>
                {
                    await PostAsync(connection, $"{Groups}{edit.GroupId}/leave/", running).ConfigureAwait(false);
                    await services.References.RemoveLabGroupAsync(edit.GroupId, running).ConfigureAwait(false);
                },
                token).ConfigureAwait(false);
            return new EditResult(ClosesRecord: true);
        },
    };

    public EditForm CancelInvitation(RecordEdit.CancelLabGroupInvitation edit) => new()
    {
        Title = "Cancel Invitation?",
        Message = $"{edit.Email} will no longer be able to join with this invitation.",
        SubmitLabel = "Cancel Invitation",
        DismissLabel = "Keep",
        IsDestructive = true,
        Submit = (_, token) => ChangeAsync(
            (connection, _, running) => PostAsync(connection, $"{Invitations}{edit.InvitationId}/cancel_invitation/", running), token),
    };

    public EditForm Accept(long invitationId) => new()
    {
        Title = "Accept Invitation",
        SubmitLabel = "Accept",
        RunsAtOnce = true,
        Submit = (_, token) => ChangeAsync(
            async (connection, services, running) =>
            {
                await PostAsync(connection, $"{Invitations}{invitationId}/accept_invitation/", running).ConfigureAwait(false);
                try
                {
                    await services.References.PullLabGroupsAsync(running).ConfigureAwait(false);
                }
                catch (ApiException)
                {
                }
            },
            token),
    };

    public EditForm Decline(RecordEdit.DeclineLabGroupInvitation edit) => new()
    {
        Title = "Decline Invitation?",
        Message = $"You won't join “{edit.Name}”. Someone has to invite you again if you change your mind.",
        SubmitLabel = "Decline",
        IsDestructive = true,
        Submit = (_, token) => ChangeAsync(
            (connection, _, running) => PostAsync(connection, $"{Invitations}{edit.InvitationId}/reject_invitation/", running), token),
    };

    public async Task<EditForm> PermissionAsync(RecordEdit.EditLabGroupPermission edit, CancellationToken cancellationToken)
    {
        LabGroupPermissionDto? current = null;
        await source.OnServerAsync(
            async (connection, _, running) => current = (await connection.Client.GetAsync<PaginatedResponse<LabGroupPermissionDto>>(
                Permissions,
                [SyncConnection.Filter("lab_group", edit.GroupId), SyncConnection.Filter("user", edit.UserId)],
                cancellationToken: running).ConfigureAwait(false)).Results.FirstOrDefault(),
            cancellationToken).ConfigureAwait(false);
        var isStaff = await source.ReadAsync((_, viewer) => Task.FromResult(viewer.IsStaff), cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Change Permissions",
            Destination = edit.Person,
            Message = isStaff ? "" : "Only site staff can change who processes jobs.",
            SubmitLabel = "Save",
            Fields =
            [
                new SwitchField(View, "View", current?.CanView == true),
                new SwitchField(Invite, "Invite", current?.CanInvite == true),
                new SwitchField(Manage, "Manage", current?.CanManage == true),
                .. isStaff ? [new SwitchField(Jobs, "Process jobs", current?.CanProcessJobs == true)] : Array.Empty<FormField>(),
            ],
            Submit = (values, token) =>
            {
                var (view, invite, manage) = (values.IsOn(View), values.IsOn(Invite), values.IsOn(Manage));
                var jobs = isStaff ? values.IsOn(Jobs) : current?.CanProcessJobs == true;
                return ChangeAsync(
                    (connection, _, running) => current is { } saved
                        ? connection.PatchAsync<UpdateLabGroupPermissionRequest, LabGroupPermissionDto>(
                            $"{Permissions}{saved.Id}/",
                            new UpdateLabGroupPermissionRequest { CanView = view, CanInvite = invite, CanManage = manage, CanProcessJobs = jobs },
                            running)
                        : connection.PostAsync<CreateLabGroupPermissionRequest, LabGroupPermissionDto>(
                            Permissions,
                            new CreateLabGroupPermissionRequest
                            {
                                User = edit.UserId, LabGroup = edit.GroupId, CanView = view, CanInvite = invite, CanManage = manage, CanProcessJobs = jobs,
                            },
                            running),
                    token);
            },
        };
    }

    private static string Text(long id) => id.ToString(CultureInfo.InvariantCulture);

    private static Task PostAsync(SyncConnection connection, string path, CancellationToken cancellationToken) =>
        connection.Client.SendNoContentAsync(HttpMethod.Post, path, cancellationToken: cancellationToken);

    private EditForm Details(string title, CachedLabGroup? group) => new()
    {
        Title = title,
        SubmitLabel = "Save",
        Fields =
        [
            new TextField(Name, "Name", group?.Name ?? "") { IsRequired = true },
            new TextField(Description, "Description (optional)", group?.GroupDescription ?? "") { IsMultiline = true },
            new SwitchField(Invites, "Allow member invites", group?.AllowMemberInvites ?? true),
            new SwitchField(Jobs, "Allow job processing", group?.AllowProcessJobs ?? false),
        ],
        Submit = async (values, token) =>
        {
            await source.OnServerAsync(
                async (connection, services, running) =>
                {
                    var saved = group is null
                        ? await connection.PostAsync<CreateLabGroupRequest, LabGroupDto>(
                            Groups,
                            new CreateLabGroupRequest
                            {
                                Name = values.Text(Name), Description = values.Text(Description) is { Length: > 0 } description ? description : null,
                                AllowMemberInvites = values.IsOn(Invites), AllowProcessJobs = values.IsOn(Jobs),
                            },
                            running).ConfigureAwait(false)
                        : await connection.PatchAsync<UpdateLabGroupRequest, LabGroupDto>(
                            $"{Groups}{group.ServerId}/",
                            new UpdateLabGroupRequest
                            {
                                Name = values.Text(Name), Description = values.Text(Description),
                                AllowMemberInvites = values.IsOn(Invites), AllowProcessJobs = values.IsOn(Jobs),
                            },
                            running).ConfigureAwait(false);
                    await services.References.StoreLabGroupAsync(saved, running).ConfigureAwait(false);
                },
                token).ConfigureAwait(false);
            return new EditResult();
        },
    };

    private async Task<EditResult> ChangeAsync(ServerEdit change, CancellationToken cancellationToken)
    {
        await source.OnServerAsync(change, cancellationToken).ConfigureAwait(false);
        return new EditResult { Refreshes = true };
    }
}

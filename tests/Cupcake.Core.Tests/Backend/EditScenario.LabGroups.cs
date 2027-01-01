using System.Net.Http.Headers;
using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Cupcake.Core.Networking.Dtos;
using Xunit;

namespace Cupcake.Core.Tests.Backend;

public sealed partial class EditScenario
{
    public static Task RunLabGroupsAsync(BackendContext backend) => RunAsync(backend, scenario => scenario.LabGroupsAsync());

    private async Task LabGroupsAsync()
    {
        await SignedInAsync(null);
        var list = new RecordLink.LabGroups();
        await EditAsync(new RecordEdit.NewLabGroup(), ("name", "Group own"), ("description", "Mass spectrometry"), ("processJobs", true));
        var row = await GroupAsync("Group own");
        Assert.Equal("1 member · Creator", row!.Detail);
        var id = Assert.IsType<RecordLink.LabGroup>(row.Link).ServerId;
        await EditAsync(new RecordEdit.EditLabGroup(id), ("description", ""), ("memberInvites", false));
        var page = await RefreshAsync(row.Link);
        Assert.DoesNotContain(SectionOf(page, "Details").Items, item => item is FieldItem { Label: "Description" });
        Assert.Contains(new FieldItem("Allows member invites", "No"), SectionOf(page, "Details").Items);
        Assert.Equal(["recorder: Creator"], People(page, "Members"));
        Assert.DoesNotContain(page.Edits, option => option.Label == "Leave Lab Group");

        var colleague = (await Assert.IsType<PeopleField>((await FormAsync(new RecordEdit.AddLabGroupMembers(id))).Fields[0])
            .Search("colleague", backend.CancellationToken)).Single(person => person.Label == "colleague");
        await EditAsync(new RecordEdit.AddLabGroupMembers(id), ("people", new RowList<string>([colleague.Id])));
        Assert.Empty(await Assert.IsType<PeopleField>((await FormAsync(new RecordEdit.AddLabGroupMembers(id))).Fields[0])
            .Search("colleague", backend.CancellationToken));

        var permissions = new RecordLink.LabGroupPermissions(id);
        await ChooseAsync(await PermissionAsync(), "Change", ("view", true), ("invite", true), ("manage", false), ("processJobs", false));
        Assert.Equal("View, Invite", (await PermissionAsync()).Detail);
        await ChooseAsync(await PermissionAsync(), "Change", ("invite", false), ("processJobs", true));
        Assert.Equal("View, Process jobs", (await PermissionAsync()).Detail);

        await EditAsync(new RecordEdit.InviteToLabGroup(id), ("email", "newcomer@example.org"), ("message", "Join us"));
        page = await RefreshAsync(row.Link);
        Assert.Equal(["newcomer@example.org: Invited by Rec Order"], People(page, "Pending Invitations"));
        await ChooseAsync(Assert.Single(SectionOf(page, "Pending Invitations").Items), "Cancel Invite");
        await ChooseAsync(SectionOf(page, "Members").Items.Cast<EntryItem>().Single(member => member.Title == "colleague"), "Remove");
        page = await RefreshAsync(row.Link);
        Assert.Equal(["recorder: Creator"], People(page, "Members"));
        Assert.DoesNotContain(page.Sections, section => section.Title == "Pending Invitations");

        var login = await backend.Auth.LoginAsync("colleague", BackendContext.Password, backend.CancellationToken);
        var authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        foreach (var name in new[] { "Group joined", "Group declined" })
        {
            var group = await backend.Client.SendAsync<CreateLabGroupRequest, LabGroupDto>(
                HttpMethod.Post, "lab-groups/", new CreateLabGroupRequest { Name = name }, null, authorization, backend.CancellationToken);
            await backend.Client.SendAsync<CreateLabGroupInvitationRequest, LabGroupInvitationDto>(
                HttpMethod.Post, $"lab-groups/{group.Id}/invite_user/",
                new CreateLabGroupInvitationRequest { InvitedEmail = "recorder@example.org", Message = "Welcome" }, null, authorization, backend.CancellationToken);
        }

        var invitation = await InvitationAsync("Group declined");
        Assert.Equal(("Invited by colleague", "Welcome"), (invitation!.Detail, invitation.Text));
        await ChooseAsync(invitation, "Decline");
        await ChooseAsync((await InvitationAsync("Group joined"))!, "Accept");
        Assert.Null(await InvitationAsync("Group joined"));
        Assert.Null(await InvitationAsync("Group declined"));
        Assert.Null(await GroupAsync("Group declined"));
        page = await RefreshAsync((await GroupAsync("Group joined"))!.Link);
        Assert.True((await ChooseAsync(page, "Leave Lab Group")).ClosesRecord);
        Assert.Null(await GroupAsync("Group joined"));

        static IEnumerable<string> People(DetailPage page, string section) =>
            SectionOf(page, section).Items.Cast<EntryItem>().Select(person => $"{person.Title}: {person.Detail}");

        async Task<LinkItem?> GroupAsync(string name) =>
            (await RefreshAsync(list)).Sections[0].Items.Cast<LinkItem>().SingleOrDefault(group => group.Title == name);

        async Task<EntryItem> PermissionAsync() =>
            (await RefreshAsync(permissions)).Sections[0].Items.Cast<EntryItem>().Single(member => member.Title == "colleague");

        async Task<EntryItem?> InvitationAsync(string name) =>
            (await RefreshAsync(new RecordLink.LabGroupInvitations())).Sections[0].Items.Cast<EntryItem>().SingleOrDefault(entry => entry.Title == name);
    }
}

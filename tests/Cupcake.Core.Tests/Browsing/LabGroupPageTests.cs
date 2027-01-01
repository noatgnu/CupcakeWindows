using System.Net;
using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Tests.Sync;
using Xunit;

namespace Cupcake.Core.Tests.Browsing;

public sealed class LabGroupPageTests : IDisposable
{
    private const string MyGroups = "GET lab-groups/my_groups/";
    private const string Permissions = "GET lab-group-permissions/";
    private readonly SyncHarness harness = new();

    public LabGroupPageTests()
    {
        Source = new BrowseSource(harness.Notebook, harness.Sync, () => false, new FixedClock(DateTimeOffset.UnixEpoch));
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private BrowseSource Source { get; }

    public void Dispose() => harness.Dispose();

    [Fact]
    public async Task GroupsTheServerNoLongerReturnsLeaveTheList()
    {
        await harness.SaveAsync(new CachedLabGroup { ServerId = 1, Name = "Left" }, new CachedLabGroup { ServerId = 2, Name = "Old name" });
        harness.On(MyGroups, SyncHarness.Page(Group(2, "Imaging", isCreator: true), Group(3, "Proteomics", path: ["Institute", "Proteomics"])));
        var rows = (await RefreshAsync(new RecordLink.LabGroups())).Sections[0].Items.Cast<LinkItem>().OrderBy(row => row.Title).ToList();
        Assert.Equal(["Imaging", "Institute › Proteomics"], rows.Select(row => row.Title));
        Assert.Equal(["2 members · Creator", "2 members"], rows.Select(row => row.Detail));
        Assert.Equal(new RecordLink.LabGroup(3), rows[1].Link);
    }

    [Fact]
    public async Task AFailedRefreshRemovesNothing()
    {
        await harness.SaveAsync(new CachedLabGroup { ServerId = 1, Name = "Kept" });
        harness.On(MyGroups, """{"detail": "Busy."}""", HttpStatusCode.ServiceUnavailable);
        var page = RecordPage.For(Source, new RecordLink.LabGroups());
        await Assert.ThrowsAnyAsync<Cupcake.Core.Networking.ApiException>(() => page.RefreshAsync([], false, Cancellation));
        Assert.Single((await page.LoadAsync([], Cancellation))!.Sections[0].Items);
    }

    [Theory]
    [InlineData(false, false, false, "Leave Lab Group", "")]
    [InlineData(true, false, false, "Leave Lab Group", "Invite Member")]
    [InlineData(true, true, false, "Edit, Manage Permissions, Leave Lab Group", "Invite Member")]
    [InlineData(true, true, true, "Edit, Manage Permissions, Leave Lab Group", "Invite Member, Add Member")]
    public async Task OnlyWhatTheServerAllowsIsOffered(bool canInvite, bool canManage, bool isStaff, string onPage, string onMembers)
    {
        await harness.SaveAsync(new InstanceMetadata { CurrentUserId = 9, IsStaff = isStaff });
        harness.On("GET lab-groups/2/", Group(2, "Imaging", canInvite: canInvite, canManage: canManage))
            .On("GET lab-groups/2/members/", SyncHarness.Page("""{"id": 7, "username": "founder"}""", """{"id": 9, "username": "me"}"""));
        var page = await RefreshAsync(new RecordLink.LabGroup(2));
        Assert.Equal(onPage, Labels(page.Edits));
        var members = page.Sections.Single(section => section.Title == "Members");
        Assert.Equal(onMembers, Labels(members.Edits));
        Assert.Empty(members.Items[0].Edits);
        Assert.Equal(canManage ? "Remove" : "", Labels(members.Items[1].Edits));
        Assert.Equal(canManage, harness.Requests.Any(request => request.Route == "GET lab-group-invitations/"));
    }

    [Fact]
    public async Task ProcessingJobsIsLeftAloneUnlessStaffChangeIt()
    {
        await harness.SaveAsync(new InstanceMetadata { CurrentUserId = 9 });
        const string Saved = """
            {"id": 4, "user": 7, "user_username": "founder", "lab_group": 2, "can_view": true, "can_invite": false, "can_manage": false, "can_process_jobs": true}
            """;
        harness.On(Permissions, SyncHarness.Page(Saved)).On("PATCH lab-group-permissions/4/", Saved);
        var form = await new RecordEditor(Source).OpenAsync(new RecordEdit.EditLabGroupPermission(2, 7, "founder"), Cancellation);
        Assert.DoesNotContain(form.Fields, field => field.Key == "processJobs");
        var values = form.CreateValues();
        values["invite"] = true;
        await form.SubmitAsync(values, Cancellation);
        Assert.Equal("""{"can_view":true,"can_invite":true,"can_manage":false,"can_process_jobs":true}""", harness.Requests[^1].Body);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AssigningStaffLinksToPermissionsForManagers(bool canManage)
    {
        var job = new CachedInstrumentJob { ServerId = 5, LabGroupServerId = 2 };
        await harness.SaveAsync(job, new InstanceMetadata { CurrentUserId = 9 }, new CachedLabGroup { ServerId = 2, Name = "Imaging", CanManage = canManage });
        harness.On("GET lab-groups/2/members/", SyncHarness.Page("""{"id": 7, "username": "founder"}"""));
        var form = await new RecordEditor(Source).OpenAsync(new RecordEdit.AssignJobStaff(job.ClientId), Cancellation);
        Assert.Equal(
            canManage ? [new RecordLink.LabGroupPermissions(2)] : Array.Empty<RecordLink>(), form.Fields.OfType<LinkField>().Select(field => field.Link));
    }

    private static string Labels(IEnumerable<EditOption> options) => string.Join(", ", options.Select(option => option.Label));

    private static string Group(
        long id, string name, bool isCreator = false, bool canInvite = false, bool canManage = false, string[]? path = null)
    {
        static string Json(bool value) => value ? "true" : "false";
        var segments = string.Join(", ", (path ?? [name]).Select((segment, index) => $$"""{"id": {{index + 1}}, "name": "{{segment}}"}"""));
        return $$"""
            {"id": {{id}}, "name": "{{name}}", "description": null, "parent_group": null, "full_path": [{{segments}}], "creator": 7, "creator_name": "founder",
             "is_active": true, "allow_member_invites": true, "allow_process_jobs": false, "member_count": 2, "sub_groups_count": 0,
             "is_creator": {{Json(isCreator)}}, "is_member": true, "can_invite": {{Json(canInvite)}}, "can_manage": {{Json(canManage)}}, "can_process_jobs": false}
            """;
    }

    private async Task<DetailPage> RefreshAsync(RecordLink link)
    {
        var page = RecordPage.For(Source, link);
        await page.RefreshAsync([], false, Cancellation);
        return (await page.LoadAsync([], Cancellation))!;
    }
}

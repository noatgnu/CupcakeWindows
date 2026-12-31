using System.Net;
using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Cupcake.Core.Networking;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Cupcake.Core.Tests.Browsing;
using Cupcake.Core.Tests.Sync;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Cupcake.Core.Tests.Editing;

public sealed class JobEditTests : IDisposable
{
    private const long Me = 3;
    private readonly SyncHarness harness = new();
    private readonly CachedProject project = new() { ServerId = 5, ProjectName = "Kinases" };

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private BrowseSource Source => new(harness.Notebook, harness.Sync, () => false, new FixedClock(DateTimeOffset.UnixEpoch));

    private BrowseSource Offline => new(harness.Notebook, null, () => true, new FixedClock(DateTimeOffset.UnixEpoch));

    public void Dispose() => harness.Dispose();

    [Fact]
    public async Task ANewJobWaitsForItsProject()
    {
        await SaveAsync(isStaff: false, project);
        var created = Assert.IsType<RecordLink.Job>((await RunAsync(
            Source, new RecordEdit.NewJob(), ("name", " Pilot "), ("project", project.ClientId.ToString()))).Opens);
        var row = await harness.RowAsync<CachedInstrumentJob>(created.ClientId);
        Assert.Equal(("Pilot", "analysis", (Guid?)project.ClientId, "draft"), (row.JobName, row.JobType, row.ProjectClientId, row.Status));
        Assert.Equal(OutboxOperationType.CreateInstrumentJob, Assert.Single(await harness.EntriesAsync()).OperationType);

        var page = await PageAsync(Source, created);
        Assert.Equal(["Change Project"], page.Edits.Select(option => option.Label));
        await RunAsync(Source, page.Edits[0].Edit, ("project", ""));
        Assert.Null((await harness.RowAsync<CachedInstrumentJob>(created.ClientId)).ProjectClientId);
        Assert.Empty(harness.Requests);
    }

    [Theory]
    [InlineData("draft", Me, false, false, "Submit Job|Edit Job Details|Change Project|Cancel Job", true)]
    [InlineData("submitted", Me, false, false, "Cancel Job", true)]
    [InlineData("submitted", 9L, true, false, "Edit Job Details|Change Project|Cancel Job", true)]
    [InlineData("draft", 9L, true, false, "Cancel Job", true)]
    [InlineData("completed", 9L, false, true, "Edit Job Details|Change Project", true)]
    [InlineData("submitted", 9L, false, false, "", false)]
    public async Task JobsOfferWhatTheServerAllows(string status, long owner, bool isAssigned, bool isStaff, string expected, bool canAddNotes)
    {
        var job = Job(status, owner, isAssigned);
        await SaveAsync(isStaff, job);
        var page = await PageAsync(Source, new RecordLink.Job(job.ClientId));
        Assert.Equal(expected, string.Join('|', page.Edits.Select(option => option.Label)));
        Assert.Equal(canAddNotes, Section(page, "Notes").Edits.Count > 0);
        Assert.Empty((await PageAsync(Offline, new RecordLink.Job(job.ClientId))).Edits);
    }

    [Theory]
    [InlineData(null, 6L, false)]
    [InlineData(8L, null, false)]
    [InlineData(8L, 6L, true)]
    public async Task BookingAJobNeedsATableAndALabGroup(long? table, long? group, bool isOffered)
    {
        var job = Job("draft", Me, isAssigned: false);
        job.MetadataTableServerId = table;
        job.LabGroupServerId = group;
        await SaveAsync(isStaff: false, job, new CachedLabGroup { ServerId = 6, Name = "Core facility", AllowProcessJobs = true });
        var page = await PageAsync(Source, new RecordLink.Job(job.ClientId));
        Assert.Equal(isOffered, Section(page, "Bookings").Edits.Count > 0);
        Assert.Equal(group is null ? 1 : 2, Section(page, "Assignment").Edits.Count);
    }

    [Fact]
    public async Task TheJobIsSubmittedAndStoredAsTheServerAnswers()
    {
        var job = Job("draft", Me, isAssigned: false);
        await SaveAsync(isStaff: false, job);
        harness.On("POST instrument-jobs/4/submit/", $$"""{"message": "ok", "job": {{JobJson("submitted")}}}""");
        await RunAsync(Source, new RecordEdit.SubmitJob(job.ClientId));
        Assert.Equal("submitted", (await harness.RowAsync<CachedInstrumentJob>(job.ClientId)).Status);

        harness.On("POST instrument-jobs/4/cancel/", """{"error": "Cannot cancel a completed job"}""", HttpStatusCode.BadRequest);
        await Assert.ThrowsAsync<ApiHttpException>(() => RunAsync(Source, new RecordEdit.CancelJob(job.ClientId)));
        Assert.Equal("submitted", (await harness.RowAsync<CachedInstrumentJob>(job.ClientId)).Status);
    }

    [Fact]
    public async Task JobDetailsSendEveryFieldSoTheyCanBeCleared()
    {
        var job = Job("draft", Me, isAssigned: false);
        await SaveAsync(isStaff: false, job);
        harness.On("GET instrument-jobs/4/", """{"id": 4, "job_name": "Pilot", "sample_number": 2, "method": "DDA", "can_edit": true}""")
            .On("GET instrument-jobs/autocomplete_fields/", """{"funders": ["Wellcome"], "search_engines": {"DIA-NN": ["1.9", "2.0"]}}""")
            .On("PATCH instrument-jobs/4/", JobJson("draft"));
        var form = await new RecordEditor(Source).OpenAsync(new RecordEdit.EditJob(job.ClientId), Cancellation);
        Assert.Equal(["DIA-NN"], Assert.IsType<TextField>(form.Fields[2]).Suggestions);
        var values = form.CreateValues();
        values["samples"] = 2.5;
        Assert.Equal("The number of samples has to be a whole number of 1 or more.", form.ProblemWith(values));
        values["samples"] = 6.0;
        values["method"] = " ";
        await form.SubmitAsync(values, Cancellation);
        Assert.Equal(
            """{"job_name":"Pilot","sample_number":6,"search_engine":null,"search_engine_version":null,"method":null,"location":null}""",
            harness.Requests[^1].Body);
    }

    [Fact]
    public async Task AJobTheServerLocksCannotBeOpenedForEditing()
    {
        var job = Job("draft", Me, isAssigned: false);
        await SaveAsync(isStaff: false, job);
        harness.On("GET instrument-jobs/4/", """{"id": 4, "can_edit": false}""");
        var problem = await Assert.ThrowsAsync<SyncException>(
            () => new RecordEditor(Source).OpenAsync(new RecordEdit.EditJob(job.ClientId), Cancellation));
        Assert.Equal("You can't edit this job.", problem.Message);
    }

    [Theory]
    [InlineData(Me, false, "user")]
    [InlineData(9L, true, "staff")]
    public async Task JobNotesCarryTheRoleOfWhoWroteThem(long owner, bool isAssigned, string role)
    {
        var job = Job("submitted", owner, isAssigned);
        await SaveAsync(isStaff: false, job);
        await RunAsync(Source, new RecordEdit.AddJobNote(job.ClientId, NoteInput.Text), ("body", "Ready"));
        await RunAsync(Source, new RecordEdit.AddJobNote(job.ClientId, NoteInput.Sketch), ("body", "{}"));
        var notes = await harness.ReadAsync(context => context.InstrumentJobNotes.OrderBy(row => row.Order).ToListAsync(Cancellation));
        Assert.Equal([(role, "text", 0), (role, "sketch", 1)], notes.Select(note => (note.Role, note.AnnotationType, note.Order)));
        Assert.Equal(
            [OutboxOperationType.CreateInstrumentJobTextNote, OutboxOperationType.CreateInstrumentJobFileNote],
            (await harness.EntriesAsync()).Select(entry => entry.OperationType).Order());

        await RunAsync(Source, new RecordEdit.DeleteNote(NoteKind.Job, notes[1].ClientId));
        Assert.Equal(OutboxOperationType.CreateInstrumentJobTextNote, Assert.Single(await harness.EntriesAsync()).OperationType);
        Assert.Empty(harness.Requests);
    }

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    public async Task LabGroupMembersAddNotesWhetherOrNotStaffAreAssigned(bool hasStaff, bool isMember, bool canAdd)
    {
        var job = Job("submitted", 9, isAssigned: false);
        job.LabGroupServerId = 6;
        if (hasStaff)
        {
            (job.StaffServerIds, job.StaffUsernames) = ([12], ["colleague"]);
        }

        await SaveAsync(isStaff: false, job, new CachedLabGroup { ServerId = 6, Name = "Core facility", AllowProcessJobs = true, IsMember = isMember });
        var edits = Section(await PageAsync(Source, new RecordLink.Job(job.ClientId)), "Notes").Edits;
        Assert.Equal(canAdd, edits.Count > 0);
        if (canAdd)
        {
            await RunAsync(Source, edits[0].Edit, ("body", "Ready"));
            Assert.Equal("staff", (await harness.ReadAsync(context => context.InstrumentJobNotes.SingleAsync(Cancellation))).Role);
        }
    }

    [Theory]
    [InlineData(false, false, false, false)]
    [InlineData(true, false, false, true)]
    [InlineData(false, true, false, true)]
    [InlineData(false, false, true, true)]
    public async Task OwnersChooseHowToPostOnlyWhenTheyAlsoRunTheJob(bool isAssigned, bool isMember, bool isStaff, bool canChoose)
    {
        var job = Job("submitted", Me, isAssigned);
        job.LabGroupServerId = 6;
        await SaveAsync(isStaff, job, new CachedLabGroup { ServerId = 6, Name = "Core facility", AllowProcessJobs = true, IsMember = isMember });
        var edit = new RecordEdit.AddJobNote(job.ClientId, NoteInput.Text);
        var form = await new RecordEditor(Source).OpenAsync(edit, Cancellation);
        Assert.Equal(canChoose, form.Fields.Any(field => field.Key == "role"));
        await RunAsync(Source, edit, ("body", "Ready"));
        Assert.Equal("user", (await harness.ReadAsync(context => context.InstrumentJobNotes.SingleAsync(Cancellation))).Role);
    }

    [Fact]
    public async Task SomeoneWhoAskedForAndRunsAJobChoosesHowToPost()
    {
        var job = Job("submitted", Me, isAssigned: true);
        await SaveAsync(isStaff: false, job);
        await RunAsync(Source, new RecordEdit.AddJobNote(job.ClientId, NoteInput.Text), ("role", "staff"), ("body", "Ready"));
        Assert.Equal("staff", (await harness.ReadAsync(context => context.InstrumentJobNotes.SingleAsync(Cancellation))).Role);
    }

    [Theory]
    [InlineData(null, true, true, "Delete Note")]
    [InlineData(7L, true, true, "Cross Out|Delete Note")]
    [InlineData(7L, false, false, "")]
    public async Task OnlyTheAuthorChangesASentJobNote(long? serverId, bool canEdit, bool canDelete, string expected)
    {
        var job = Job("draft", Me, isAssigned: false);
        var note = new CachedInstrumentJobNote
        {
            ServerId = serverId, InstrumentJobClientId = job.ClientId, AnnotationText = "Ready", CanEdit = canEdit, CanDelete = canDelete,
        };
        await SaveAsync(isStaff: false, job, note);
        var item = Assert.Single(Section(await PageAsync(Source, new RecordLink.Job(job.ClientId)), "Notes").Items);
        Assert.Equal(expected, string.Join('|', item.Edits.Select(option => option.Label)));
        if (serverId is not null && canEdit)
        {
            harness.On("PATCH instrument-job-annotations/7/", "{}");
            await RunAsync(Source, item.Edits[0].Edit);
            Assert.True((await harness.RowAsync<CachedInstrumentJobNote>(note.ClientId)).Scratched);
        }
    }

    [Fact]
    public async Task DeletingAProjectKeepsItsJobs()
    {
        var job = Job("draft", Me, isAssigned: false);
        job.ProjectClientId = project.ClientId;
        await SaveAsync(isStaff: false, project, job, new CachedTranscriptionTerm
        {
            Text = "phospho", Scope = TranscriptionTermScope.Project, ProjectClientId = project.ClientId,
        });
        harness.On("DELETE projects/5/", "", HttpStatusCode.NoContent);
        Assert.True((await RunAsync(Source, new RecordEdit.DeleteProject(project.ClientId))).ClosesRecord);
        Assert.Null((await harness.RowAsync<CachedInstrumentJob>(job.ClientId)).ProjectClientId);
        Assert.Equal(0, await harness.ReadAsync(async context =>
            await context.Projects.CountAsync(Cancellation) + await context.TranscriptionTerms.CountAsync(Cancellation)));
    }

    private static string JobJson(string status) => $$"""{"id": 4, "job_name": "Pilot", "job_type": "analysis", "status": "{{status}}", "user": 3}""";

    private static CachedInstrumentJob Job(string status, long owner, bool isAssigned) => new()
    {
        ServerId = 4, JobName = "Pilot", Status = status, OwnerServerId = owner, StaffServerIds = isAssigned ? [Me] : [],
        StaffUsernames = isAssigned ? ["me"] : [],
    };

    private static DetailSection Section(DetailPage page, string title) => page.Sections.Single(section => section.Title == title);

    private static async Task<DetailPage> PageAsync(BrowseSource source, RecordLink link) =>
        (await RecordPage.For(source, link).LoadAsync([], Cancellation))!;

    private static async Task<EditResult> RunAsync(BrowseSource source, RecordEdit edit, params (string Key, object? Value)[] entries)
    {
        var form = await new RecordEditor(source).OpenAsync(edit, Cancellation);
        var values = form.CreateValues();
        foreach (var (key, value) in entries)
        {
            values[key] = value;
        }

        return await form.SubmitAsync(values, Cancellation);
    }

    private Task SaveAsync(bool isStaff, params object[] rows) =>
        harness.SaveAsync([new InstanceMetadata { CurrentUserId = Me, IsStaff = isStaff }, .. rows]);
}

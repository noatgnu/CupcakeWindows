using System.Net;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Cupcake.Core.Tests.Sync;

public sealed class PullTests : IDisposable
{
    private readonly SyncHarness harness = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose() => harness.Dispose();

    [Fact]
    public async Task OnlyRecordsTheServerConfirmsAreGoneAreMarkedMissing()
    {
        await harness.SaveAsync(
            Project(1), Project(2), Project(3), new CachedProject { ProjectName = "Local" });
        harness.On("GET projects/", SyncHarness.Page("""{"id": 1, "project_name": "P1"}"""))
            .On("GET projects/3/", """{"detail": "Broken."}""", HttpStatusCode.BadGateway);

        await harness.Sync.SyncAllAsync();

        Assert.Equal(["P2"], await MissingAsync());
        harness.On("GET projects/", SyncHarness.Page("""{"id": 1, "project_name": "P1"}""", """{"id": 2, "project_name": "P2"}"""));
        await harness.Sync.SyncAllAsync();
        Assert.Empty(await MissingAsync());
    }

    [Fact]
    public async Task LosingTheConnectionMarksNothingMissing()
    {
        await harness.SaveAsync(Project(2), Project(3));
        harness.On("GET projects/2/", (_, _) => SyncHarness.NoConnection())
            .On("GET projects/3/", (_, _) => SyncHarness.NoConnection());

        await harness.Sync.SyncAllAsync();

        Assert.Empty(await MissingAsync());
        Assert.Single(harness.Requests, request => request.Route is "GET projects/2/" or "GET projects/3/");
    }

    [Fact]
    public async Task PullingDoesNotUndoChangesThatAreStillQueued()
    {
        var session = new CachedSession { ServerId = 3, Enabled = true, Status = "draft" };
        var note = new CachedSessionAnnotation { ServerId = 6, SessionClientId = session.ClientId, AnnotationText = "", Transcription = "mine" };
        await harness.SaveAsync(session, new CachedStorageObject { ServerId = 1, ObjectType = "freezer", ObjectName = "F", AccessLabGroups = [4] });
        await harness.QueueAsync(note, OutboxOperationType.UpdateSessionAnnotationTranscription);
        await harness.SaveAsync(context => context.EnqueueAsync(new UpdateStorageObjectAccessPayload(1), Guid.NewGuid(), Cancellation));
        harness.On("PATCH session-annotations/6/", "{}", HttpStatusCode.BadGateway)
            .On("PATCH storage-objects/1/", "{}", HttpStatusCode.BadGateway)
            .On("GET sessions/", SyncHarness.Page("""{"id": 3, "unique_id": "u", "enabled": true, "protocols": []}"""))
            .On(
                "GET session-annotations/",
                SyncHarness.Page(
                    """{"id": 6, "session": 3, "annotation": 1, "annotation_text": "x", "annotation_type": "audio", "order": 0, "transcription": "theirs"}"""))
            .On(
                "GET storage-objects/",
                SyncHarness.Page("""{"id": 1, "object_type": "freezer", "object_name": "Renamed", "access_lab_groups": []}"""));

        await harness.Sync.SyncAllAsync();

        Assert.Equal("mine", (await harness.RowAsync<CachedSessionAnnotation>(note.ClientId)).Transcription);
        var place = await harness.ReadAsync(context => context.StorageObjects.SingleAsync(Cancellation));
        Assert.Equal("Renamed", place.ObjectName);
        Assert.Equal([4L], place.AccessLabGroups);
    }

    [Fact]
    public async Task DictationTermsAreReplacedExceptThoseChangedHere()
    {
        await harness.SaveAsync(
            new CachedTranscriptionTerm { ServerId = 1, Text = "gone" },
            new CachedTranscriptionTerm { ServerId = 2, Text = "edited here", PendingUpdate = true },
            new CachedTranscriptionTerm { ServerId = 3, Text = "deleted here", PendingDeletion = true },
            new CachedTranscriptionTerm { Text = "new here" });
        harness.On(
            "GET transcription-terms/",
            SyncHarness.Page(
                """{"id": 2, "text": "theirs", "scope": "global"}""",
                """{"id": 3, "text": "theirs", "scope": "global"}""",
                """{"id": 4, "text": "added", "scope": "global"}"""));

        await harness.Sync.SyncAllAsync();

        Assert.Equal(
            ["added", "deleted here", "edited here", "new here"],
            await harness.ReadAsync(context => context.TranscriptionTerms.Select(term => term.Text).OrderBy(text => text).ToListAsync(Cancellation)));
    }

    [Fact]
    public async Task UnreadNotificationsCountOnlyThoseFromTheSystem()
    {
        harness.On("GET notifications/unread/", SyncHarness.Page("""{"id": "a"}""", """{"id": "b", "sender": 4}"""));
        await harness.Sync.SyncAllAsync();
        Assert.Equal(1, harness.Sync.Notifications.UnreadCount);

        harness.On("GET notifications/unread/", "{}", HttpStatusCode.NotFound);
        await harness.Sync.SyncAllAsync();
        Assert.Null(harness.Sync.Notifications.UnreadCount);
    }

    [Fact]
    public async Task AskingTwiceForAFullSyncRunsItOnce()
    {
        using var release = new ManualResetEventSlim();
        harness.On("GET protocols/", (_, _) =>
        {
            release.Wait(Cancellation);
            return StubHandler.Json(SyncHarness.Page());
        });

        var first = harness.Sync.SyncAllAsync();
        var second = harness.Sync.SyncAllAsync();
        release.Set();
        await Task.WhenAll(first, second);

        Assert.Single(harness.Requests, request => request.Route == "GET protocols/");
    }

    private static CachedProject Project(long id) => new() { ServerId = id, ProjectName = $"P{id}" };

    private Task<List<string>> MissingAsync() => harness.ReadAsync(context => context.Projects
        .Where(project => project.MissingSince != null)
        .Select(project => project.ProjectName)
        .ToListAsync(Cancellation));
}

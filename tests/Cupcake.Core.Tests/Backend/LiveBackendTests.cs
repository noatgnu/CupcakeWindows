using System.Collections.Concurrent;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Storage;
using Cupcake.Core.Sync;
using Cupcake.Core.Tests.Sync;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Cupcake.Core.Tests.Backend;

[Collection("Backend")]
public sealed class LiveBackendTests
{
    [Fact]
    public async Task TimersAndTasksArriveFromTheServer()
    {
        var server = Environment.GetEnvironmentVariable("CUPCAKE_TEST_SERVER");
        Assert.SkipWhen(string.IsNullOrEmpty(server), "CUPCAKE_TEST_SERVER is not set.");
        var baseUrl = new Uri(server!);
        Assert.True(baseUrl.IsLoopback, "This test writes data, so it only runs against a backend on this computer.");
        var directory = Directory.CreateTempSubdirectory("cupcake-live-").FullName;
        using var http = new HttpClient();
        var backend = new BackendContext(http, baseUrl, TestContext.Current.CancellationToken);
        try
        {
            await backend.SignInAsync();
            var sync = new NotebookSync(backend.CreateSignedInClient(), Notebook.Open(new LocalDataPaths(directory).StandaloneNotebook));
            var (timers, tasks) = (new ConcurrentQueue<LiveEvent>(), new ConcurrentQueue<LiveEvent>());
            using var first = sync.Live.Subscribe(LiveTopic.Timers, timers.Enqueue);
            using var second = sync.Live.Subscribe(LiveTopic.Notifications, tasks.Enqueue);
            await LiveServer.UntilAsync(() => timers.Contains(new LiveEvent.Connected()) && tasks.Contains(new LiveEvent.Connected()));

            var session = await backend.PostAsync<CreateSessionRequest, SessionDto>("sessions/", new CreateSessionRequest { Name = "Live", Protocols = [] });
            var timer = await backend.PostAsync<CreateTimeKeeperRequest, TimeKeeperDto>(
                "time-keepers/", new CreateTimeKeeperRequest { Session = session.Id, CurrentDuration = 90, OriginalDuration = 90 });
            await backend.PostAsync<object, TimeKeeperActionResponse>($"time-keepers/{timer.Id}/start_timer/", new { });
            await LiveServer.UntilAsync(() => timers.Contains(new LiveEvent.TimerChanged(session.Id)));

            var table = await backend.PostAsync<object, SavedTable>("metadata-tables/", new { name = "Live", sample_count = 1 });
            var task = await backend.PostAsync<AsyncExportRequest, AsyncTaskCreatedResponse>(
                "async-export/sdrf_file/",
                new AsyncExportRequest { MetadataTableId = table.Id, MetadataColumnIds = [], SampleNumber = 1, IncludePools = false, IncludeAnnotationTool = false });
            await LiveServer.UntilAsync(() => tasks.OfType<LiveEvent.TaskChanged>().Any(change => change.TaskId == task.TaskId && change.Status is "SUCCESS" or "FAILURE"));
            await sync.StopAsync();
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(directory, recursive: true);
        }
    }

    private sealed record SavedTable(long Id);
}

using System.Net;
using Cupcake.Core.Auth;
using Cupcake.Core.Networking;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Storage;
using Cupcake.Core.Sync;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Cupcake.Core.Tests.Sync;

public sealed class SyncHarness : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("cupcake-tests-").FullName;
    private readonly List<(string Prefix, Func<HttpRequestMessage, string, HttpResponseMessage> Respond)> routes = [];

    public SyncHarness(AttachSdrfHandler? attachHandler = null)
    {
        Notebook = Open("first");
        Client = new ApiClient(new HttpClient(new StubHandler(Respond)), new Uri("https://lab.example.org/api/v1/"), AuthService.DeviceAuthorization("device+token"));
        Sync = new NotebookSync(Client, Notebook, attachHandler, Live.ConnectAsync, TimeSpan.FromMilliseconds(10));
    }

    public Notebook Notebook { get; }

    public ApiClient Client { get; }

    public LiveServer Live { get; } = new();

    public NotebookSync Sync { get; }

    public List<Sent> Requests { get; } = [];

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public static HttpResponseMessage NoConnection() => throw new HttpRequestException("offline");

    public static string Page(params string[] items) => $$"""{"count": {{items.Length}}, "next": null, "results": [{{string.Join(", ", items)}}]}""";

    public Notebook Open(string name) => Notebook.Open(new LocalDataPaths(Path.Combine(directory, name)).StandaloneNotebook);

    public SyncHarness On(string methodAndPath, string json, HttpStatusCode status = HttpStatusCode.OK) =>
        On(methodAndPath, (_, _) => StubHandler.Json(json, status));

    public SyncHarness On(string methodAndPath, Func<HttpRequestMessage, string, HttpResponseMessage> respond)
    {
        routes.Insert(0, (methodAndPath, respond));
        return this;
    }

    public async Task<TResult> ReadAsync<TResult>(Func<NotebookContext, Task<TResult>> read)
    {
        using var context = Notebook.CreateContext();
        return await read(context);
    }

    public async Task SaveAsync(Func<NotebookContext, Task> change)
    {
        using var context = Notebook.CreateContext();
        await change(context);
        await context.SaveChangesAsync(Cancellation);
    }

    public Task SaveAsync(params object[] rows) => SaveAsync(context =>
    {
        context.AddRange(rows);
        return Task.CompletedTask;
    });

    public async Task<OutboxEntry> QueueAsync(IServerLinked row, OutboxOperationType operation)
    {
        OutboxEntry entry = null!;
        await SaveAsync(async context =>
        {
            context.Add(row);
            entry = await context.EnqueueAsync(operation, row.ClientId, Cancellation);
        });
        return entry;
    }

    public Task<TRow> RowAsync<TRow>(Guid clientId)
        where TRow : class, IServerLinked =>
        ReadAsync(context => context.Set<TRow>().SingleAsync(row => row.ClientId == clientId, Cancellation));

    public Task<IReadOnlyList<OutboxEntry>> EntriesAsync() => Sync.Changes.ListAsync(Cancellation);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(directory, recursive: true);
    }

    private HttpResponseMessage Respond(HttpRequestMessage request, string body)
    {
        var key = $"{request.Method} {request.RequestUri!.AbsolutePath["/api/v1/".Length..]}";
        Requests.Add(new Sent(
            key, body, request.Headers.TryGetValues(IdempotencyKey.HeaderName, out var values) ? values.Single() : null));
        var route = routes.Find(candidate => candidate.Prefix == key);
        return route.Respond is null
            ? StubHandler.Json(
                request.Method == HttpMethod.Get && !char.IsDigit(key[^2]) ? Page() : """{"detail": "Not found."}""",
                request.Method == HttpMethod.Get && !char.IsDigit(key[^2]) ? HttpStatusCode.OK : HttpStatusCode.NotFound)
            : route.Respond(request, body);
    }

    public sealed record Sent(string Route, string Body, string? IdempotencyKey);
}

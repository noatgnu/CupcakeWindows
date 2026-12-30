using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Cupcake.Core.Networking;
using Xunit;

namespace Cupcake.Core.Tests.Networking;

public sealed class ApiClientTests
{
    private static readonly AuthenticationHeaderValue Token = new("DeviceToken", "abc");

    private sealed record Widget(string DisplayName);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static ApiClient ClientFor(HttpMessageHandler handler, string baseUrl = "https://example.test/api/v1/") =>
        new(new HttpClient(handler), new Uri(baseUrl));

    [Fact]
    public async Task EscapesQueryAndSendsAuthorization()
    {
        var handler = new StubHandler((_, _) => StubHandler.Json("""{"display_name": "Foo"}"""));

        var widget = await ClientFor(handler).GetAsync<Widget>("widgets/", [new("search", "a&b c+d")], Token, Cancellation);

        Assert.Equal("Foo", widget.DisplayName);
        Assert.Equal(["GET https://example.test/api/v1/widgets/?search=a%26b%20c%2Bd DeviceToken abc"], handler.Requests);
    }

    [Fact]
    public async Task SendsIdempotencyKeyOnPostOnly()
    {
        var keys = new List<string>();
        var client = ClientFor(new StubHandler((request, _) =>
        {
            keys.Add(request.Headers.TryGetValues(IdempotencyKey.HeaderName, out var values) ? values.Single() : "none");
            return StubHandler.Json("""{"display_name": "Foo"}""");
        }));

        using (IdempotencyKey.Use("key-1"))
        {
            await client.SendAsync<object, Widget>(HttpMethod.Post, "widgets/", new { }, cancellationToken: Cancellation);
            await client.SendAsync<object, Widget>(HttpMethod.Patch, "widgets/1/", new { }, cancellationToken: Cancellation);
        }

        await client.SendAsync<object, Widget>(HttpMethod.Post, "widgets/", new { }, cancellationToken: Cancellation);
        Assert.Equal(["key-1", "none", "none"], keys);
    }

    [Fact]
    public async Task ForcedOfflineSendsNothing()
    {
        var handler = new StubHandler((_, _) => StubHandler.Json("""{"display_name": "Foo"}"""));
        var client = ClientFor(handler);
        client.ForceOffline = true;

        await Assert.ThrowsAsync<ApiTransportException>(() => client.GetAsync<Widget>("widgets/", cancellationToken: Cancellation));
        Assert.Empty(handler.Requests);

        client.ForceOffline = false;
        await client.GetAsync<Widget>("widgets/", cancellationToken: Cancellation);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task FollowsPagesOverHttpsWhenTheProxiedServerLinksToHttp()
    {
        var handler = new StubHandler((request, _) => StubHandler.Json(request.RequestUri!.Query.Contains("offset", StringComparison.Ordinal)
            ? """{"count": 2, "next": null, "results": [{"display_name": "B"}]}"""
            : """{"count": 2, "next": "http://example.test/api/v1/widgets/?limit=1&offset=1", "results": [{"display_name": "A"}]}"""));

        var widgets = await ClientFor(handler).GetAllAsync<Widget>("widgets/", pageSize: 1, authorization: Token, cancellationToken: Cancellation);

        Assert.Equal(["A", "B"], widgets.Select(widget => widget.DisplayName));
        Assert.Equal("GET https://example.test/api/v1/widgets/?limit=1&offset=1 DeviceToken abc", handler.Requests[1]);
    }

    [Theory]
    [InlineData("https://files.example.org/a.txt")]
    [InlineData("https://example.test:8443/a.txt")]
    [InlineData("http://files.example.org/a.txt")]
    public async Task NeverSendsTheTokenToAnotherServer(string url)
    {
        var handler = new StubHandler((_, _) => StubHandler.Json("x"));

        await ClientFor(handler).DownloadAsync(new Uri(url), Token, Cancellation);

        Assert.Equal([$"GET {url} none"], handler.Requests);
    }

    [Fact]
    public async Task KeepsHttpForALocalHttpServer()
    {
        var handler = new StubHandler((_, _) => StubHandler.Json("x"));

        await ClientFor(handler, "http://127.0.0.1:8000/api/v1/").DownloadAsync(new Uri("http://127.0.0.1:8000/media/a.txt"), Token, Cancellation);

        Assert.Equal(["GET http://127.0.0.1:8000/media/a.txt DeviceToken abc"], handler.Requests);
    }

    [Fact]
    public async Task ReportsConnectionFailuresAndUnreadableResponsesSeparately()
    {
        var unreachable = ClientFor(new StubHandler((_, _) => throw new HttpRequestException("no route")));
        await Assert.ThrowsAsync<ApiTransportException>(() => unreachable.GetAsync<Widget>("widgets/", cancellationToken: Cancellation));

        foreach (var body in new[] { "<html>", "null", "{}", """{"display_name": null}""" })
        {
            var client = ClientFor(new StubHandler((_, _) => StubHandler.Json(body)));
            await Assert.ThrowsAsync<ApiDecodingException>(() => client.GetAsync<Widget>("widgets/", cancellationToken: Cancellation));
        }
    }

    [Fact]
    public async Task CancellationIsNotReportedAsAConnectionFailure()
    {
        using var source = new CancellationTokenSource();
        var client = ClientFor(new StubHandler((_, _) =>
        {
            source.Cancel();
            throw new TaskCanceledException();
        }));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetAsync<Widget>("widgets/", cancellationToken: source.Token));
    }

    [Fact]
    public async Task FailedDownloadKeepsTheExistingFile()
    {
        var directory = Directory.CreateTempSubdirectory("cupcake-tests-").FullName;
        try
        {
            var destination = Path.Combine(directory, "a.bin");
            await File.WriteAllTextAsync(destination, "old", Cancellation);
            var failing = ClientFor(new StubHandler((_, _) => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new BrokenStream()) }));
            var url = new Uri("https://example.test/media/a.bin");

            await Assert.ThrowsAsync<ApiTransportException>(() => failing.DownloadFileAsync(url, destination, cancellationToken: Cancellation));
            Assert.Equal("old", await File.ReadAllTextAsync(destination, Cancellation));
            Assert.Equal([destination], Directory.GetFiles(directory));

            var working = ClientFor(new StubHandler((_, _) => StubHandler.Json("new!")));
            Assert.Equal(4, await working.DownloadFileAsync(url, destination, cancellationToken: Cancellation));
            Assert.Equal("new!", await File.ReadAllTextAsync(destination, Cancellation));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private sealed class BrokenStream : MemoryStream
    {
        private bool started;

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (started)
            {
                throw new IOException("connection reset");
            }

            started = true;
            return ValueTask.FromResult(Encoding.UTF8.GetBytes("partial", buffer.Span));
        }
    }
}

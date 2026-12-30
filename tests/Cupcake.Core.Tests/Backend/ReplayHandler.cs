using System.Net;
using System.Text;
using Xunit;

namespace Cupcake.Core.Tests.Backend;

public sealed class ReplayHandler(Recording recording) : HttpMessageHandler
{
    private int next;

    public void AssertFinished() => Assert.Equal(recording.Exchanges.Count, next);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Assert.True(next < recording.Exchanges.Count, $"Unexpected request {request.Method} {request.RequestUri}");
        var exchange = recording.Exchanges[next++];
        Assert.Equal($"{exchange.Method} {exchange.PathAndQuery}", $"{request.Method} {request.RequestUri!.PathAndQuery}");
        Assert.Equal(exchange.RequestBody, await RequestText.ReadAsync(request, cancellationToken));
        return new HttpResponseMessage((HttpStatusCode)exchange.Status)
        {
            Content = new ByteArrayContent(Encoding.UTF8.GetBytes(exchange.ResponseBody)),
            RequestMessage = request,
        };
    }
}

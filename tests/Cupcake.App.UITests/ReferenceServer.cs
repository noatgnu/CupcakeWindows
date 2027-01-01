using System.Net;
using System.Net.Sockets;
using Cupcake.Core.Tests.Reference;

namespace Cupcake.App.UITests;

public sealed class ReferenceServer : IDisposable
{
    private readonly HttpListener listener = new();
    private readonly ReferenceFiles files;

    public ReferenceServer()
    {
        var root = $"http://localhost:{FreePort()}/";
        Address = $"{root}latest";
        files = new ReferenceFiles(Address);
        listener.Prefixes.Add(root);
        listener.Start();
        _ = ServeAsync();
    }

    public string Address { get; }

    public bool Stalls { get; set; }

    public void Dispose() => listener.Close();

    private static int FreePort()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }

    private async Task ServeAsync()
    {
        while (listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await listener.GetContextAsync();
            }
            catch (Exception exception) when (exception is HttpListenerException or ObjectDisposedException)
            {
                return;
            }

            using var request = new HttpRequestMessage(HttpMethod.Get, context.Request.Url);
            using var answer = files.Respond(request);
            context.Response.StatusCode = (int)answer.StatusCode;
            if (Stalls && context.Request.Url!.AbsolutePath.EndsWith(".gz", StringComparison.Ordinal))
            {
                var content = await answer.Content.ReadAsByteArrayAsync();
                await context.Response.OutputStream.WriteAsync(content.AsMemory(0, content.Length / 2));
                await context.Response.OutputStream.FlushAsync();
                continue;
            }

            await using var body = context.Response.OutputStream;
            await answer.Content.CopyToAsync(body);
        }
    }
}

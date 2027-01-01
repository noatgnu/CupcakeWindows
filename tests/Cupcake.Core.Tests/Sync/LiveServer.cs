using System.Collections.Concurrent;
using System.IO.Pipelines;
using System.Net.WebSockets;
using System.Text;
using Xunit;

namespace Cupcake.Core.Tests.Sync;

public sealed class LiveServer
{
    private readonly ConcurrentDictionary<string, WebSocket> sockets = [];

    public ConcurrentQueue<(Uri Address, string Origin)> Connections { get; } = [];

    public bool Refuses { get; set; }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public static async Task UntilAsync(Func<bool> isTrue)
    {
        while (!isTrue())
        {
            await Task.Delay(5, Cancellation);
        }
    }

    public bool IsOpen(string path) => sockets.TryGetValue(path, out var socket) && socket.State == WebSocketState.Open;

    public Task<WebSocket> ConnectAsync(Uri address, string origin, CancellationToken cancellationToken)
    {
        Connections.Enqueue((address, origin));
        if (Refuses)
        {
            throw new WebSocketException("refused");
        }

        var (up, down) = (new Pipe(), new Pipe());
        sockets[address.AbsolutePath] = WebSocket.CreateFromStream(new Duplex(up.Reader.AsStream(), down.Writer.AsStream()), new WebSocketCreationOptions { IsServer = true });
        return Task.FromResult(WebSocket.CreateFromStream(new Duplex(down.Reader.AsStream(), up.Writer.AsStream()), new WebSocketCreationOptions()));
    }

    public async Task SendAsync(string path, string message)
    {
        await UntilAsync(() => IsOpen(path));
        var data = Encoding.UTF8.GetBytes(message);
        await sockets[path].SendAsync(data.AsMemory(0, data.Length / 2), WebSocketMessageType.Text, false, Cancellation);
        await sockets[path].SendAsync(data.AsMemory(data.Length / 2), WebSocketMessageType.Text, true, Cancellation);
    }

    public async Task<string> ReadAsync(string path)
    {
        await UntilAsync(() => IsOpen(path));
        var buffer = new byte[1024];
        var read = await sockets[path].ReceiveAsync(buffer, Cancellation);
        return Encoding.UTF8.GetString(buffer, 0, read.Count);
    }

    public void Drop(string path)
    {
        if (sockets.TryRemove(path, out var socket))
        {
            socket.Dispose();
        }
    }

    private sealed class Duplex(Stream input, Stream output) : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() => output.Flush();

        public override Task FlushAsync(CancellationToken cancellationToken) => output.FlushAsync(cancellationToken);

        public override int Read(byte[] buffer, int offset, int count) => input.Read(buffer, offset, count);

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => input.ReadAsync(buffer, cancellationToken);

        public override void Write(byte[] buffer, int offset, int count) => output.Write(buffer, offset, count);

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) => output.WriteAsync(buffer, cancellationToken);

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            input.Dispose();
            output.Dispose();
            base.Dispose(disposing);
        }
    }
}

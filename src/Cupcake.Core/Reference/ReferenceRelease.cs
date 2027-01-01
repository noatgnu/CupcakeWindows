using System.IO.Compression;
using System.Net.Http.Json;
using System.Text.Json;
using Cupcake.Core.Sync;

namespace Cupcake.Core.Reference;

public sealed record ReferenceTable(string Name, Uri Address, int RowCount, long CompressedBytes, long UncompressedBytes)
{
    public string Title => ReferenceTables.NameOf(Name);
}

public sealed class ReferenceRelease(HttpClient client, Uri? address = null)
{
    private const string Unreachable = "The reference data can't be downloaded right now. Check your internet connection and try again.";
    private const string Missing = "The latest reference data release is incomplete. Try again later.";
    private const string Damaged = "The download was damaged. Try again.";
    private const string NoRoom = "Cupcake couldn't save the download on this computer.";
    private const string ManifestPrefix = "manifest-";
    private const string AgentName = "Cupcake";
    private const int BufferSize = 128 * 1024;
    private static readonly Uri Latest = new("https://api.github.com/repos/noatgnu/cupcake-webgui/releases/latest");
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    public async Task<IReadOnlyList<ReferenceTable>> TablesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var release = await ReadAsync<Release>(address ?? Latest, cancellationToken).ConfigureAwait(false);
            var assets = release.Assets.ToLookup(asset => asset.Name, asset => asset.BrowserDownloadUrl);
            var listing = release.Assets.FirstOrDefault(asset => asset.Name.StartsWith(ManifestPrefix, StringComparison.Ordinal))
                ?? throw new SyncException(Missing);
            var manifest = await ReadAsync<Manifest>(listing.BrowserDownloadUrl, cancellationToken).ConfigureAwait(false);
            return
            [
                .. manifest.Tables
                    .Where(table => ReferenceTables.CanImport(table.Name))
                    .Select(table => new ReferenceTable(
                        table.Name, assets[table.File].FirstOrDefault() ?? throw new SyncException(Missing),
                        table.RowCount, table.CompressedBytes, table.UncompressedBytes)),
            ];
        }
        catch (JsonException exception)
        {
            throw new SyncException(Missing, exception);
        }
    }

    public async Task DownloadAsync(ReferenceTable table, string destination, IProgress<long>? progress, CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync(table.Address, cancellationToken).ConfigureAwait(false);
        await using var counted = new CountedStream(await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false), progress);
        await using var unpacked = new GZipStream(counted, CompressionMode.Decompress);
        await using var target = CreateFile(destination);
        var buffer = new byte[BufferSize];
        while (await NextAsync(unpacked, buffer, cancellationToken).ConfigureAwait(false) is > 0 and var count)
        {
            try
            {
                await target.WriteAsync(buffer.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
            }
            catch (IOException exception)
            {
                throw new SyncException(NoRoom, exception);
            }
        }

        if (target.Length != table.UncompressedBytes)
        {
            throw new SyncException(Damaged);
        }
    }

    private static async Task<int> NextAsync(GZipStream unpacked, byte[] buffer, CancellationToken cancellationToken)
    {
        try
        {
            return await unpacked.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidDataException exception)
        {
            throw new SyncException(Damaged, exception);
        }
        catch (Exception exception) when (exception is IOException or HttpRequestException)
        {
            throw new SyncException(Unreachable, exception);
        }
    }

    private static FileStream CreateFile(string destination)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            return File.Create(destination);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new SyncException(NoRoom, exception);
        }
    }

    private async Task<T> ReadAsync<T>(Uri from, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(from, cancellationToken).ConfigureAwait(false);
        try
        {
            return await response.Content.ReadFromJsonAsync<T>(Options, cancellationToken).ConfigureAwait(false) ?? throw new SyncException(Missing);
        }
        catch (Exception exception) when (exception is IOException or HttpRequestException)
        {
            throw new SyncException(Unreachable, exception);
        }
    }

    private async Task<HttpResponseMessage> SendAsync(Uri from, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, from);
        request.Headers.UserAgent.ParseAdd(AgentName);
        try
        {
            var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                return response;
            }

            response.Dispose();
            throw new SyncException(Unreachable);
        }
        catch (Exception exception) when (exception is HttpRequestException || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new SyncException(Unreachable, exception);
        }
    }

    private sealed record Release(IReadOnlyList<Asset> Assets);

    private sealed record Asset(string Name, Uri BrowserDownloadUrl);

    private sealed record Manifest(IReadOnlyList<ManifestTable> Tables);

    private sealed record ManifestTable(string Name, string File, int RowCount, long UncompressedBytes, long CompressedBytes);

    private sealed class CountedStream(Stream inner, IProgress<long>? progress) : Stream
    {
        private long received;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => received; set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => Counted(inner.Read(buffer, offset, count));

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            Counted(await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false));

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override void Flush() => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }

        private int Counted(int count)
        {
            received += count;
            progress?.Report(received);
            return count;
        }
    }
}

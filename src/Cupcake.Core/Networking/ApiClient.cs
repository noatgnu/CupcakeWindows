using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Cupcake.Core.Networking.Json;

namespace Cupcake.Core.Networking;

public sealed class ApiClient
{
    private const int DefaultPageSize = 200;
    private const int MaximumErrorBodyLength = 64 * 1024;
    private readonly HttpClient httpClient;
    private readonly AuthenticationHeaderValue? defaultAuthorization;
    private volatile bool forceOffline;

    public ApiClient(HttpClient httpClient, Uri baseUrl, AuthenticationHeaderValue? defaultAuthorization = null)
    {
        if (!baseUrl.IsAbsoluteUri || !baseUrl.AbsolutePath.EndsWith('/'))
        {
            throw new ArgumentException("The API address must be absolute and end with a slash.", nameof(baseUrl));
        }

        this.httpClient = httpClient;
        this.defaultAuthorization = defaultAuthorization;
        BaseUrl = baseUrl;
    }

    public Uri BaseUrl { get; }

    public bool ForceOffline
    {
        get => forceOffline;
        set
        {
            if (forceOffline != value)
            {
                forceOffline = value;
                ForceOfflineChanged?.Invoke();
            }
        }
    }

    internal string? Token => defaultAuthorization?.Parameter;

    internal event Action? ForceOfflineChanged;

    public Uri UrlFor(string path, IEnumerable<KeyValuePair<string, string>>? query = null)
    {
        var builder = new UriBuilder(BaseUrl);
        builder.Path += path;
        if (query is not null)
        {
            builder.Query = string.Join('&', query.Select(item => $"{Uri.EscapeDataString(item.Key)}={Uri.EscapeDataString(item.Value)}"));
        }

        return builder.Uri;
    }

    public Task<TResponse> GetAsync<TResponse>(
        string path,
        IEnumerable<KeyValuePair<string, string>>? query = null,
        AuthenticationHeaderValue? authorization = null,
        CancellationToken cancellationToken = default) =>
        ReadAsync<TResponse>(HttpMethod.Get, UrlFor(path, query), null, authorization, cancellationToken);

    public Task<TResponse> GetAsync<TResponse>(
        Uri url,
        AuthenticationHeaderValue? authorization = null,
        CancellationToken cancellationToken = default) =>
        ReadAsync<TResponse>(HttpMethod.Get, url, null, authorization, cancellationToken);

    public async IAsyncEnumerable<IReadOnlyList<TItem>> GetPagesAsync<TItem>(
        string path,
        IEnumerable<KeyValuePair<string, string>>? query = null,
        int pageSize = DefaultPageSize,
        AuthenticationHeaderValue? authorization = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        Uri? url = UrlFor(path, [.. query ?? [], new("limit", pageSize.ToString(System.Globalization.CultureInfo.InvariantCulture))]);
        while (url is not null)
        {
            var page = await GetAsync<PaginatedResponse<TItem>>(url, authorization, cancellationToken).ConfigureAwait(false);
            yield return page.Results;
            url = Uri.TryCreate(page.Next, UriKind.Absolute, out var next) ? next : null;
        }
    }

    public async Task<IReadOnlyList<TItem>> GetAllAsync<TItem>(
        string path,
        IEnumerable<KeyValuePair<string, string>>? query = null,
        int pageSize = DefaultPageSize,
        AuthenticationHeaderValue? authorization = null,
        CancellationToken cancellationToken = default)
    {
        var items = new List<TItem>();
        await foreach (var page in GetPagesAsync<TItem>(path, query, pageSize, authorization, cancellationToken).ConfigureAwait(false))
        {
            items.AddRange(page);
        }

        return items;
    }

    public Task<TResponse> SendAsync<TBody, TResponse>(
        HttpMethod method,
        string path,
        TBody body,
        IEnumerable<KeyValuePair<string, string>>? query = null,
        AuthenticationHeaderValue? authorization = null,
        CancellationToken cancellationToken = default)
    {
        return ReadAsync<TResponse>(method, UrlFor(path, query), JsonContentOf(body), authorization, cancellationToken);
    }

    public async Task SendWithoutReplyAsync<TBody>(
        HttpMethod method, string path, TBody body, CancellationToken cancellationToken = default)
    {
        using var response = await SendRequestAsync(method, UrlFor(path), JsonContentOf(body), null, cancellationToken).ConfigureAwait(false);
    }

    public Task<TResponse> SendMultipartAsync<TResponse>(
        string path,
        MultipartForm form,
        IEnumerable<KeyValuePair<string, string>>? query = null,
        AuthenticationHeaderValue? authorization = null,
        CancellationToken cancellationToken = default) =>
        ReadAsync<TResponse>(HttpMethod.Post, UrlFor(path, query), form.ToContent(), authorization, cancellationToken);

    public async Task SendNoContentAsync(
        HttpMethod method,
        string path,
        IEnumerable<KeyValuePair<string, string>>? query = null,
        AuthenticationHeaderValue? authorization = null,
        CancellationToken cancellationToken = default)
    {
        using var response = await SendRequestAsync(method, UrlFor(path, query), null, authorization, cancellationToken).ConfigureAwait(false);
    }

    public Task<byte[]> GetBytesAsync(
        string path,
        IEnumerable<KeyValuePair<string, string>>? query = null,
        AuthenticationHeaderValue? authorization = null,
        CancellationToken cancellationToken = default) =>
        ReadBytesAsync(HttpMethod.Get, UrlFor(path, query), null, authorization, cancellationToken);

    public async Task<DownloadedData> DownloadAsync(
        Uri url,
        AuthenticationHeaderValue? authorization = null,
        CancellationToken cancellationToken = default)
    {
        using var response = await SendRequestAsync(HttpMethod.Get, url, null, authorization, cancellationToken).ConfigureAwait(false);
        var disposition = response.Content.Headers.ContentDisposition;
        var data = await ReadContentAsync(response, cancellationToken).ConfigureAwait(false);
        return new DownloadedData(data, (disposition?.FileNameStar ?? disposition?.FileName)?.Trim('"'));
    }

    public async Task<long> DownloadFileAsync(
        Uri url,
        string destination,
        AuthenticationHeaderValue? authorization = null,
        CancellationToken cancellationToken = default)
    {
        using var response = await SendRequestAsync(HttpMethod.Get, url, null, authorization, cancellationToken).ConfigureAwait(false);
        var partial = $"{destination}.{Guid.NewGuid():N}.partial";
        try
        {
            long length;
            await using (var file = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await using var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                await CopyAsync(source, file, cancellationToken).ConfigureAwait(false);
                length = file.Length;
            }

            File.Move(partial, destination, overwrite: true);
            return length;
        }
        finally
        {
            File.Delete(partial);
        }
    }

    private static ByteArrayContent JsonContentOf<TBody>(TBody body)
    {
        var content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(body, ApiJson.Options));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return content;
    }

    private static async Task CopyAsync(Stream source, Stream destination, CancellationToken cancellationToken)
    {
        var buffer = new byte[81920];
        while (true)
        {
            int read;
            try
            {
                read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (IsTransportFailure(exception, cancellationToken))
            {
                throw new ApiTransportException(exception);
            }

            if (read == 0)
            {
                return;
            }

            await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<byte[]> ReadContentAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            return await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (IsTransportFailure(exception, cancellationToken))
        {
            throw new ApiTransportException(exception);
        }
    }

    private static bool IsTransportFailure(Exception exception, CancellationToken cancellationToken) =>
        exception is HttpRequestException or IOException
        || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested);

    private async Task<TResponse> ReadAsync<TResponse>(
        HttpMethod method,
        Uri url,
        HttpContent? content,
        AuthenticationHeaderValue? authorization,
        CancellationToken cancellationToken)
    {
        var body = await ReadBytesAsync(method, url, content, authorization, cancellationToken).ConfigureAwait(false);
        try
        {
            return JsonSerializer.Deserialize<TResponse>(body, ApiJson.Options) ?? throw new JsonException("The response was null.");
        }
        catch (JsonException exception)
        {
            throw new ApiDecodingException(body, exception);
        }
    }

    private async Task<byte[]> ReadBytesAsync(
        HttpMethod method,
        Uri url,
        HttpContent? content,
        AuthenticationHeaderValue? authorization,
        CancellationToken cancellationToken)
    {
        using var response = await SendRequestAsync(method, url, content, authorization, cancellationToken).ConfigureAwait(false);
        return await ReadContentAsync(response, cancellationToken).ConfigureAwait(false);
    }

    private async Task<HttpResponseMessage> SendRequestAsync(
        HttpMethod method,
        Uri url,
        HttpContent? content,
        AuthenticationHeaderValue? authorization,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, MatchServerScheme(url)) { Content = content };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (IsOnServer(request.RequestUri!))
        {
            request.Headers.Authorization = authorization ?? defaultAuthorization;
        }

        if (method == HttpMethod.Post && IdempotencyKey.Current is { } key)
        {
            request.Headers.Add(IdempotencyKey.HeaderName, key);
        }

        if (ForceOffline)
        {
            throw new ApiTransportException(null, "Cupcake is working offline.");
        }

        HttpResponseMessage response;
        try
        {
            response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (IsTransportFailure(exception, cancellationToken))
        {
            throw new ApiTransportException(exception);
        }

        if (response.IsSuccessStatusCode)
        {
            return response;
        }

        using (response)
        {
            var body = await ReadContentAsync(response, cancellationToken).ConfigureAwait(false);
            throw new ApiHttpException(response.StatusCode, body.Length > MaximumErrorBodyLength ? body[..MaximumErrorBodyLength] : body);
        }
    }

    private Uri MatchServerScheme(Uri url)
    {
        if (BaseUrl.Scheme != Uri.UriSchemeHttps || url.Scheme != Uri.UriSchemeHttp || url.Host != BaseUrl.Host)
        {
            return url;
        }

        return new UriBuilder(url) { Scheme = Uri.UriSchemeHttps, Port = url.IsDefaultPort ? BaseUrl.Port : url.Port }.Uri;
    }

    private bool IsOnServer(Uri url) => url.Scheme == BaseUrl.Scheme && url.Authority == BaseUrl.Authority;
}

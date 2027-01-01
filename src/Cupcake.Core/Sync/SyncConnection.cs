using System.Globalization;
using System.Net;
using Cupcake.Core.Networking;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Sync;

internal delegate Task StorePage<TDto>(NotebookContext context, IReadOnlyList<TDto> page, CancellationToken cancellationToken);

internal sealed class SyncConnection(ApiClient client, Notebook notebook)
{
    private const string TablePath = "metadata-tables/";
    private readonly SemaphoreSlim storing = new(1, 1);
    private readonly SemaphoreSlim sending = new(1, 1);

    public ApiClient Client { get; } = client;

    public Notebook Notebook { get; } = notebook;

    public PendingAttachments Attachments { get; } = new(notebook.Paths);

    public Task<TResponse> PostAsync<TBody, TResponse>(string path, TBody body, CancellationToken cancellationToken) =>
        Client.SendAsync<TBody, TResponse>(HttpMethod.Post, path, body, QueryFor(path), cancellationToken: cancellationToken);

    public Task<TResponse> PatchAsync<TBody, TResponse>(string path, TBody body, CancellationToken cancellationToken) =>
        Client.SendAsync<TBody, TResponse>(HttpMethod.Patch, path, body, QueryFor(path), cancellationToken: cancellationToken);

    public Task<TResponse> GetAsync<TResponse>(string path, CancellationToken cancellationToken) =>
        Client.GetAsync<TResponse>(path, QueryFor(path), cancellationToken: cancellationToken);

    public async Task<TResult> ReadAsync<TResult>(Func<NotebookContext, Task<TResult>> read)
    {
        using var context = Notebook.CreateContext();
        return await read(context).ConfigureAwait(false);
    }

    public Task<IReadOnlyList<TDto>> GetAllAsync<TDto>(string path, string filter, long value, CancellationToken cancellationToken) =>
        Client.GetAllAsync<TDto>(path, [Filter(filter, value)], cancellationToken: cancellationToken);

    public Task<TResponse> UploadAsync<TResponse>(string path, MultipartForm form, CancellationToken cancellationToken) =>
        Client.SendMultipartAsync<TResponse>(path, form, QueryFor(path), cancellationToken: cancellationToken);

    private static KeyValuePair<string, string>[]? QueryFor(string path) =>
        path.StartsWith(TablePath, StringComparison.Ordinal) && path.Length > TablePath.Length ? [new("admin_view", "true")] : null;

    public static KeyValuePair<string, string> Filter(string name, long value) => new(name, value.ToString(CultureInfo.InvariantCulture));

    public Task DeleteAsync(string path, CancellationToken cancellationToken) =>
        Client.SendNoContentAsync(HttpMethod.Delete, path, QueryFor(path), cancellationToken: cancellationToken);

    public async Task WithoutSendingAsync(Func<Task> work, CancellationToken cancellationToken)
    {
        await sending.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await work().ConfigureAwait(false);
        }
        finally
        {
            sending.Release();
        }
    }

    public async Task SaveAsync(Func<NotebookContext, Task> change, CancellationToken cancellationToken)
    {
        await storing.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using var context = Notebook.CreateContext();
            await change(context).ConfigureAwait(false);
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            storing.Release();
        }
    }

    public Task LinkAsync<TRow>(Guid clientId, long serverId, Action<TRow> apply, CancellationToken cancellationToken)
        where TRow : class, IServerLinked =>
        SaveAsync(
            async context =>
            {
                var row = await context.RequireAsync<TRow>(clientId, cancellationToken).ConfigureAwait(false);
                await context.LinkAsync(row, serverId, cancellationToken).ConfigureAwait(false);
                apply(row);
            },
            cancellationToken);

    public Task RemoveLinkedAsync<TRow>(long serverId, CancellationToken cancellationToken)
        where TRow : class, IServerLinked =>
        SaveAsync(
            async context => context.RemoveRange(
                await context.Set<TRow>().Where(row => row.ServerId == serverId).ToListAsync(cancellationToken).ConfigureAwait(false)),
            cancellationToken);

    public async Task PullAsync<TDto>(string path, StorePage<TDto> store, CancellationToken cancellationToken)
    {
        await foreach (var page in Client.GetPagesAsync<TDto>(path, cancellationToken: cancellationToken).ConfigureAwait(false))
        {
            await SaveAsync(context => store(context, page, cancellationToken), cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task PullTrackedAsync<TRow, TDto>(
        string path, Func<TDto, long> serverId, StorePage<TDto> store, CancellationToken cancellationToken)
        where TRow : class, ITrackedResource
    {
        var seen = new HashSet<long>();
        await PullAsync<TDto>(
            path,
            async (context, page, token) =>
            {
                await store(context, page, token).ConfigureAwait(false);
                seen.UnionWith(page.Select(serverId));
            },
            cancellationToken).ConfigureAwait(false);
        var missing = await ConfirmMissingAsync<TDto>(
            path, await UnseenAsync<TRow>(seen, cancellationToken).ConfigureAwait(false), store, cancellationToken).ConfigureAwait(false);
        if (missing.Count > 0)
        {
            await SaveAsync(context => MarkMissingAsync<TRow>(context, missing, cancellationToken), cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task MarkMissingAsync<TRow>(NotebookContext context, HashSet<long> missing, CancellationToken cancellationToken)
        where TRow : class, ITrackedResource
    {
        var rows = await context.Set<TRow>().Where(row => row.MissingSince == null).ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var row in rows.Where(row => row.TrackedServerId is { } id && missing.Contains(id)))
        {
            row.MissingSince = DateTimeOffset.UtcNow;
        }
    }

    private async Task<List<long>> UnseenAsync<TRow>(HashSet<long> seen, CancellationToken cancellationToken)
        where TRow : class, ITrackedResource
    {
        using var context = Notebook.CreateContext();
        var rows = await context.Set<TRow>().AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. rows.Select(row => row.TrackedServerId).OfType<long>().Where(id => !seen.Contains(id))];
    }

    private async Task<HashSet<long>> ConfirmMissingAsync<TDto>(
        string path, List<long> candidates, StorePage<TDto> store, CancellationToken cancellationToken)
    {
        var missing = new HashSet<long>();
        foreach (var id in candidates)
        {
            try
            {
                var dto = await GetAsync<TDto>($"{path}{id}/", cancellationToken).ConfigureAwait(false);
                await SaveAsync(context => store(context, [dto], cancellationToken), cancellationToken).ConfigureAwait(false);
            }
            catch (ApiHttpException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
            {
                missing.Add(id);
            }
            catch (ApiTransportException)
            {
                break;
            }
            catch (ApiException)
            {
            }
        }

        return missing;
    }
}

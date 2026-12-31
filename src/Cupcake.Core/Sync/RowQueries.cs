using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Sync;

internal static class RowQueries
{
    public const string MissingRow = "What this change belongs to is no longer in this notebook.";

    public static async Task<Dictionary<long, TRow>> LinkedRowsAsync<TRow>(
        this NotebookContext context, IEnumerable<long> serverIds, CancellationToken cancellationToken)
        where TRow : class, IServerLinked
    {
        var ids = serverIds.Distinct().Select(id => (long?)id).ToList();
        var rows = await context.Set<TRow>().Where(row => ids.Contains(row.ServerId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.GroupBy(row => row.ServerId!.Value).ToDictionary(group => group.Key, group => group.First());
    }

    public static async Task<Dictionary<long, Guid>> ClientIdsAsync<TRow>(
        this NotebookContext context, IEnumerable<long> serverIds, CancellationToken cancellationToken)
        where TRow : class, IServerLinked
    {
        var ids = serverIds.Distinct().Select(id => (long?)id).ToList();
        var rows = await context.Set<TRow>()
            .Where(row => ids.Contains(row.ServerId))
            .Select(row => new { row.ServerId, row.ClientId })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows.GroupBy(row => row.ServerId!.Value).ToDictionary(group => group.Key, group => group.First().ClientId);
    }

    public static async Task<TRow> RequireAsync<TRow>(this NotebookContext context, Guid clientId, CancellationToken cancellationToken)
        where TRow : class, IServerLinked =>
        await context.Set<TRow>().FirstOrDefaultAsync(row => row.ClientId == clientId, cancellationToken).ConfigureAwait(false)
        ?? throw new SyncException(MissingRow);

    public static async Task<CachedInstrument> RequireInstrumentAsync(
        this NotebookContext context, long serverId, CancellationToken cancellationToken) =>
        await context.Instruments.FirstOrDefaultAsync(row => row.ServerId == serverId, cancellationToken).ConfigureAwait(false)
        ?? throw new SyncException(MissingRow);

    public static Task<long?> ServerIdOfAsync<TRow>(this NotebookContext context, Guid clientId, CancellationToken cancellationToken)
        where TRow : class, IServerLinked =>
        context.Set<TRow>().Where(row => row.ClientId == clientId).Select(row => row.ServerId).FirstOrDefaultAsync(cancellationToken);

    public static async Task<long> RequireServerIdAsync<TRow>(
        this NotebookContext context, Guid clientId, CancellationToken cancellationToken)
        where TRow : class, IServerLinked =>
        await context.ServerIdOfAsync<TRow>(clientId, cancellationToken).ConfigureAwait(false) ?? throw new ParentNotSyncedException();

    public static async Task<long> RequireParentAsync<TRow>(
        this NotebookContext context, Guid? clientId, CancellationToken cancellationToken)
        where TRow : class, IServerLinked =>
        clientId is { } id
            ? await context.RequireServerIdAsync<TRow>(id, cancellationToken).ConfigureAwait(false)
            : throw new ParentNotSyncedException();

    public static async Task UpsertLinkedAsync<TRow, TDto>(
        this NotebookContext context,
        IReadOnlyList<TDto> dtos,
        Func<TDto, long> serverId,
        Func<TDto, TRow?> create,
        Action<TRow, TDto> apply,
        CancellationToken cancellationToken)
        where TRow : class, IServerLinked
    {
        var rows = await context.LinkedRowsAsync<TRow>(dtos.Select(serverId), cancellationToken).ConfigureAwait(false);
        foreach (var dto in dtos)
        {
            if (!rows.TryGetValue(serverId(dto), out var row))
            {
                row = create(dto);
                if (row is null)
                {
                    continue;
                }

                row.ServerId = serverId(dto);
                context.Add(row);
                rows.Add(serverId(dto), row);
            }

            apply(row, dto);
        }
    }

    public static async Task UpsertKeyedAsync<TRow, TDto>(
        this NotebookContext context,
        IReadOnlyList<TDto> dtos,
        Func<TDto, long> serverId,
        Func<TDto, TRow> create,
        Action<TRow, TDto> apply,
        CancellationToken cancellationToken)
        where TRow : class, IServerKeyed
    {
        var ids = dtos.Select(serverId).Distinct().ToList();
        var rows = await context.Set<TRow>()
            .Where(row => ids.Contains(row.ServerId))
            .ToDictionaryAsync(row => row.ServerId, cancellationToken)
            .ConfigureAwait(false);
        foreach (var dto in dtos)
        {
            if (!rows.TryGetValue(serverId(dto), out var row))
            {
                row = create(dto);
                context.Add(row);
                rows.Add(serverId(dto), row);
            }

            apply(row, dto);
        }
    }

    public static async Task RecordAuthorsAsync<TDto>(
        this NotebookContext context,
        RecordAuthorKind kind,
        IEnumerable<TDto> dtos,
        Func<TDto, (long ServerId, long? AuthorId, string? Username)> author,
        CancellationToken cancellationToken)
    {
        var authors = dtos.Select(author).Where(row => row.AuthorId is not null || row.Username is not null).ToList();
        var ids = authors.Select(row => row.ServerId).Distinct().ToList();
        var existing = await context.RecordAuthors
            .Where(row => row.Kind == kind && ids.Contains(row.RecordServerId))
            .ToDictionaryAsync(row => row.RecordServerId, cancellationToken)
            .ConfigureAwait(false);
        foreach (var (serverId, authorId, username) in authors)
        {
            if (!existing.TryGetValue(serverId, out var row))
            {
                row = new CachedRecordAuthor { Kind = kind, RecordServerId = serverId };
                context.Add(row);
                existing.Add(serverId, row);
            }

            row.AuthorServerId = authorId;
            row.AuthorUsername = username;
        }
    }

    public static async Task<HashSet<Guid>> QueuedClientIdsAsync(
        this NotebookContext context, OutboxOperationType operation, CancellationToken cancellationToken) =>
        [.. await context.OutboxEntries
            .Where(entry => entry.OperationType == operation)
            .Select(entry => entry.RelatedClientId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false)];
}

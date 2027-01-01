using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Sync;

public sealed class OutboxChanges(Notebook notebook, AttachSdrfHandler? attachHandler = null)
{
    public async Task<IReadOnlyList<OutboxEntry>> ListAsync(CancellationToken cancellationToken = default)
    {
        using var context = notebook.CreateContext();
        return await context.OutboxEntries
            .AsNoTracking()
            .OrderBy(entry => entry.Sequence)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyDictionary<Guid, OutboxOutcome>> OutcomesAsync(
        IReadOnlyCollection<Guid> entryIds, CancellationToken cancellationToken = default)
    {
        using var context = notebook.CreateContext();
        var entries = await context.OutboxEntries
            .AsNoTracking()
            .Where(entry => entryIds.Contains(entry.Id))
            .ToDictionaryAsync(entry => entry.Id, cancellationToken)
            .ConfigureAwait(false);
        return entryIds.Distinct().ToDictionary(id => id, id => entries.TryGetValue(id, out var entry) ? Outcome(entry) : default);
    }

    public async Task RetryAsync(Guid entryId, CancellationToken cancellationToken = default)
    {
        using var context = notebook.CreateContext();
        if (await context.OutboxEntries.FindAsync([entryId], cancellationToken).ConfigureAwait(false) is not { } entry
            || entry.Status == OutboxEntryStatus.Conflict)
        {
            return;
        }

        Requeue(entry);
        foreach (var child in await context.OutboxEntries
            .Where(other => other.Status == OutboxEntryStatus.Rejected && other.LastError == OutboxMessages.ParentRejected)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false))
        {
            Requeue(child);
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        if (AttachPayload(entry) is { } payload)
        {
            await NotifyAsync(new AttachSdrfEvent.Requeued(
                payload.DocumentId, payload.JobClientId, payload.JobName, entryId, payload.SnapshotVersion)).ConfigureAwait(false);
        }
    }

    public async Task DiscardAsync(Guid entryId, CancellationToken cancellationToken = default)
    {
        using var context = notebook.CreateContext();
        if (await context.OutboxEntries.FindAsync([entryId], cancellationToken).ConfigureAwait(false) is not { } entry)
        {
            return;
        }

        context.Remove(entry);
        if (entry.OperationType == OutboxOperationType.DeleteFavouriteMetadataOption
            && await context.FavouriteMetadataOptions.FindAsync([entry.RelatedClientId], cancellationToken).ConfigureAwait(false) is { } favourite)
        {
            favourite.PendingDeletion = false;
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        if (AttachPayload(entry) is { } payload)
        {
            await NotifyAsync(new AttachSdrfEvent.Discarded(payload.DocumentId, payload.JobClientId)).ConfigureAwait(false);
        }
    }

    public async Task KeepMineAsync(Guid entryId, CancellationToken cancellationToken = default)
    {
        using var context = notebook.CreateContext();
        if (await context.OutboxEntries.FindAsync([entryId], cancellationToken).ConfigureAwait(false) is not { } entry
            || !MetadataEdit.IsEdit(entry))
        {
            return;
        }

        var edit = MetadataEdit.From(entry);
        entry.PayloadJson = edit.Bulk is { } bulk
            ? OutboxPayload.Write(bulk with { ExpectedUpdatedAt = null })
            : OutboxPayload.Write(edit.Single! with { ExpectedUpdatedAt = null });
        Requeue(entry);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    internal async Task NotifyFailedAsync(OutboxEntry entry, string reason)
    {
        if (AttachPayload(entry) is { } payload)
        {
            await NotifyAsync(new AttachSdrfEvent.Failed(payload.DocumentId, payload.JobClientId, reason)).ConfigureAwait(false);
        }
    }

    internal Task<AttachSdrfReupload?> NotifyAsync(AttachSdrfEvent attachEvent) =>
        attachHandler is null ? Task.FromResult<AttachSdrfReupload?>(null) : attachHandler(attachEvent);

    private static OutboxOutcome Outcome(OutboxEntry entry) =>
        entry.Status is OutboxEntryStatus.Rejected or OutboxEntryStatus.Conflict
            ? new OutboxOutcome(OutboxOutcomeKind.Rejected, entry.LastError ?? "")
            : new OutboxOutcome(OutboxOutcomeKind.Waiting, entry.LastError);

    private static void Requeue(OutboxEntry entry)
    {
        entry.Status = OutboxEntryStatus.Pending;
        entry.LastError = null;
    }

    private static AttachLocalSdrfToJobPayload? AttachPayload(OutboxEntry entry)
    {
        if (entry.OperationType != OutboxOperationType.AttachLocalSdrfToJob)
        {
            return null;
        }

        try
        {
            return OutboxPayload.Read<AttachLocalSdrfToJobPayload>(entry);
        }
        catch (SyncException)
        {
            return null;
        }
    }
}

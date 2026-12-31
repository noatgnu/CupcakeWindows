using System.Net;
using Cupcake.Core.Networking;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Sync;

internal sealed class OutboxReplay(SyncConnection connection, SyncServices services, OutboxChanges changes)
{
    public async Task RunAsync(Action<SyncProgress> report, CancellationToken cancellationToken)
    {
        foreach (var id in await WaitingIdsAsync(cancellationToken).ConfigureAwait(false))
        {
            await connection.WithoutSendingAsync(
                async () =>
                {
                    if (await FindAsync(id, cancellationToken).ConfigureAwait(false) is { } entry)
                    {
                        report(new SyncProgress(SyncDirection.Push, $"Pushing {entry.OperationType.Label()}…"));
                        await SendAsync(entry, cancellationToken).ConfigureAwait(false);
                    }
                },
                cancellationToken).ConfigureAwait(false);
        }
    }

    private static Result Judge(OutboxEntry entry, Exception exception)
    {
        var isAttach = entry.OperationType == OutboxOperationType.AttachLocalSdrfToJob;
        return exception switch
        {
            ApiTransportException transport => Result.Retry(transport.UserFacingMessage),
            ApiHttpException { IsIdempotentRequestInProgress: true } => Result.Retry(OutboxMessages.StillProcessing),
            ApiHttpException { StatusCode: HttpStatusCode.Conflict } when MetadataEdit.IsEdit(entry) =>
                new Result(OutboxEntryStatus.Conflict, OutboxMessages.MetadataConflict),
            ApiHttpException { StatusCode: HttpStatusCode.Forbidden } when isAttach => Result.Reject(OutboxMessages.AttachForbidden),
            ApiHttpException { StatusCode: HttpStatusCode.Forbidden or HttpStatusCode.NotFound or HttpStatusCode.Gone } =>
                Result.Reject(isAttach ? OutboxMessages.AttachTargetDeleted : OutboxMessages.Unavailable),
            ApiHttpException { StatusCode: HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity } rejected =>
                Result.Reject(rejected.UserFacingMessage),
            ApiException failure when isAttach => Result.Retry(failure.UserFacingMessage),
            ApiException failure => new Result(OutboxEntryStatus.Failed, failure.UserFacingMessage),
            SyncException failure when !isAttach => new Result(OutboxEntryStatus.Failed, failure.Message),
            SyncException failure => Result.Reject(failure.Message),
            _ when isAttach => Result.Reject("Cupcake couldn't send this change."),
            _ => new Result(OutboxEntryStatus.Failed, "Cupcake couldn't send this change."),
        };
    }

    private async Task<List<Guid>> WaitingIdsAsync(CancellationToken cancellationToken)
    {
        using var context = connection.Notebook.CreateContext();
        return await OutboxQueue.Waiting(context).Select(entry => entry.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<OutboxEntry?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        using var context = connection.Notebook.CreateContext();
        return await OutboxQueue.Waiting(context)
            .AsNoTracking()
            .FirstOrDefaultAsync(entry => entry.Id == id, cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task SendAsync(OutboxEntry entry, CancellationToken cancellationToken)
    {
        try
        {
            using (IdempotencyKey.Use(entry.Id.ToString()))
            {
                await services.SendAsync(entry, cancellationToken).ConfigureAwait(false);
            }

            await connection.SaveAsync(
                async context =>
                {
                    if (await context.OutboxEntries.FindAsync([entry.Id], cancellationToken).ConfigureAwait(false) is { } sent)
                    {
                        context.Remove(sent);
                    }
                },
                cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            var result = exception is ParentNotSyncedException
                ? await WaitOrRejectAsync(entry, exception.Message, cancellationToken).ConfigureAwait(false)
                : Judge(entry, exception);
            await RecordAsync(entry.Id, result, cancellationToken).ConfigureAwait(false);
            if (result.Status == OutboxEntryStatus.Rejected)
            {
                await changes.NotifyFailedAsync(entry, result.Reason).ConfigureAwait(false);
            }
        }
    }

    private async Task<Result> WaitOrRejectAsync(OutboxEntry entry, string reason, CancellationToken cancellationToken)
    {
        using var context = connection.Notebook.CreateContext();
        return await OutboxParents.HasRejectedParentAsync(context, entry, cancellationToken).ConfigureAwait(false)
            ? Result.Reject(OutboxMessages.ParentRejected)
            : Result.Retry(reason);
    }

    private Task RecordAsync(Guid entryId, Result result, CancellationToken cancellationToken) =>
        connection.SaveAsync(
            async context =>
            {
                if (await context.OutboxEntries.FindAsync([entryId], cancellationToken).ConfigureAwait(false) is not { } entry)
                {
                    return;
                }

                entry.LastError = result.Reason;
                if (result.Status is { } status)
                {
                    entry.Status = status;
                }
                else
                {
                    entry.RetryCount++;
                }
            },
            cancellationToken);

    private sealed record Result(OutboxEntryStatus? Status, string Reason)
    {
        public static Result Retry(string reason) => new(null, reason);

        public static Result Reject(string reason) => new(OutboxEntryStatus.Rejected, reason);
    }
}

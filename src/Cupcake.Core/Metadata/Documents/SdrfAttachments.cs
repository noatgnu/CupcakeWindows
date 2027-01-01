using Cupcake.Core.Browsing;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Metadata.Documents;

public sealed class SdrfAttachments(SdrfDocuments documents, NotebookSync sync)
{
    public async Task AttachAsync(Guid documentId, Guid jobClientId, CancellationToken cancellationToken = default)
    {
        var before = documents.Require(documentId).Attachment;
        if (before is SdrfAttachment.Waiting waiting && waiting.JobClientId != jobClientId)
        {
            await sync.Changes.DiscardAsync(waiting.EntryId, cancellationToken).ConfigureAwait(false);
            before = null;
        }

        foreach (var other in documents.All.Where(other => other.Id != documentId && IsWaitingFor(other, jobClientId)))
        {
            documents.Attach(other.Id, null);
        }

        try
        {
            await sync.SaveAsync(
                async context =>
                {
                    var document = documents.Require(documentId);
                    var job = await context.RequireAsync<CachedInstrumentJob>(jobClientId, cancellationToken).ConfigureAwait(false);
                    var name = Labels.JobName(job.JobName);
                    var entry = await context.EnqueueAttachAsync(
                        new AttachLocalSdrfToJobPayload
                        {
                            DocumentId = documentId.ToString(), FileName = document.FileName, JobClientId = jobClientId, JobName = name,
                            JobServerId = job.ServerId, MetadataTableServerId = job.MetadataTableServerId, TsvSnapshot = SdrfText.Write(document),
                            SnapshotVersion = document.Version, SampleCount = Math.Max(1, document.SampleCount),
                        },
                        cancellationToken).ConfigureAwait(false);
                    documents.Attach(documentId, new SdrfAttachment.Waiting(jobClientId, name, entry.Id));
                },
                cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            documents.Attach(documentId, before);
            throw;
        }
    }

    public async Task RemoveAsync(Guid documentId, CancellationToken cancellationToken = default)
    {
        if (documents.Find(documentId)?.Attachment is SdrfAttachment.Waiting waiting)
        {
            await sync.Changes.DiscardAsync(waiting.EntryId, cancellationToken).ConfigureAwait(false);
        }

        documents.Remove(documentId);
    }

    public async Task SendLatestAsync(Guid documentId, CancellationToken cancellationToken = default)
    {
        if (documents.Find(documentId)?.Attachment is SdrfAttachment.Waiting waiting)
        {
            await sync.SaveAsync(
                async context =>
                {
                    if (documents.Find(documentId) is { } document)
                    {
                        await context.UpdateQueuedAttachAsync(
                            waiting.JobClientId, SdrfText.Write(document), document.Version, Math.Max(1, document.SampleCount), cancellationToken)
                            .ConfigureAwait(false);
                    }
                },
                cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<AttachSdrfReupload?> FollowAsync(AttachSdrfEvent change)
    {
        if (!Guid.TryParse(change.DocumentId, out var id))
        {
            return null;
        }

        switch (change)
        {
            case AttachSdrfEvent.Succeeded uploaded:
                return await FinishAsync(id, uploaded).ConfigureAwait(false);
            case AttachSdrfEvent.Requeued again:
                documents.Attach(id, new SdrfAttachment.Waiting(again.JobClientId, again.JobName, again.EntryId));
                break;
            case AttachSdrfEvent.Failed or AttachSdrfEvent.Discarded
                when documents.Find(id) is { } document && IsWaitingFor(document, change.JobClientId):
                documents.Attach(id, null);
                break;
        }

        return null;
    }

    private static bool IsWaitingFor(SdrfDocument document, Guid jobClientId) =>
        document.Attachment is SdrfAttachment.Waiting waiting && waiting.JobClientId == jobClientId;

    private async Task<AttachSdrfReupload?> FinishAsync(Guid id, AttachSdrfEvent.Succeeded uploaded)
    {
        var attached = new SdrfAttachment.Attached(uploaded.JobClientId, uploaded.JobName, uploaded.JobServerId, uploaded.TableServerId);
        var (text, version) = (uploaded.UploadedTsv, uploaded.UploadedSnapshotVersion);
        while (documents.Find(id) is { } document && IsWaitingFor(document, uploaded.JobClientId) && !documents.TryAttach(id, version, attached))
        {
            document = documents.Require(id);
            var current = SdrfText.Write(document);
            if (SdrfDifferences.Between(text, document) is not { } differences)
            {
                return new AttachSdrfReupload(current, document.Version, Math.Max(1, document.SampleCount));
            }

            await sync.SaveAsync(context => SendChangesAsync(context, differences, uploaded), CancellationToken.None).ConfigureAwait(false);
            (text, version) = (current, document.Version);
        }

        return null;
    }

    private static async Task SendChangesAsync(
        NotebookContext context, IReadOnlyList<SdrfColumnDifference> differences, AttachSdrfEvent.Succeeded uploaded)
    {
        foreach (var difference in differences)
        {
            if (difference.In(uploaded.Columns) is not { } target)
            {
                continue;
            }

            if (await context.MetadataColumns.FirstOrDefaultAsync(column => column.ServerId == target.Id).ConfigureAwait(false) is { } saved)
            {
                ColumnValues.SetSamples(saved, difference.Samples.ToDictionary(sample => sample.SampleIndex, sample => sample.Value));
            }

            await context.EnqueueSampleValuesAsync(
                new BulkUpdateMetadataColumnValuesPayload(target.Id, uploaded.TableServerId, difference.Samples, target.UpdatedAt))
                .ConfigureAwait(false);
        }
    }
}

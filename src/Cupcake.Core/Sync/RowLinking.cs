using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Sync;

internal static class RowLinking
{
    public static async Task LinkAsync<TRow>(
        this NotebookContext context, TRow row, long serverId, CancellationToken cancellationToken)
        where TRow : class, IServerLinked
    {
        var duplicates = await context.Set<TRow>()
            .Where(other => other.ServerId == serverId && other.ClientId != row.ClientId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        foreach (var duplicate in duplicates)
        {
            await MoveReferencesAsync(context, row, duplicate.ClientId, cancellationToken).ConfigureAwait(false);
            context.Remove(duplicate);
        }

        row.ServerId = serverId;
    }

    private static async Task MoveReferencesAsync(
        NotebookContext context, IServerLinked kept, Guid duplicate, CancellationToken cancellationToken)
    {
        var id = kept.ClientId;
        await MoveAsync(context.OutboxEntries.Where(row => row.RelatedClientId == duplicate), row => row.RelatedClientId = id, cancellationToken)
            .ConfigureAwait(false);
        switch (kept)
        {
            case CachedProtocol:
                await MoveAsync(context.ProtocolSections.Where(row => row.ProtocolClientId == duplicate), row => row.ProtocolClientId = id, cancellationToken)
                    .ConfigureAwait(false);
                await MoveAsync(context.TranscriptionTerms.Where(row => row.ProtocolClientId == duplicate), row => row.ProtocolClientId = id, cancellationToken)
                    .ConfigureAwait(false);
                await MoveAsync(
                    context.Sessions,
                    row =>
                    {
                        if (row.ProtocolClientIds.Contains(duplicate))
                        {
                            row.ProtocolClientIds = [.. row.ProtocolClientIds.Select(client => client == duplicate ? id : client).Distinct()];
                        }
                    },
                    cancellationToken).ConfigureAwait(false);
                break;
            case CachedProtocolSection:
                await MoveAsync(context.ProtocolSteps.Where(row => row.SectionClientId == duplicate), row => row.SectionClientId = id, cancellationToken)
                    .ConfigureAwait(false);
                break;
            case CachedProtocolStep:
                await MoveAsync(context.StepAnnotations.Where(row => row.StepClientId == duplicate), row => row.StepClientId = id, cancellationToken)
                    .ConfigureAwait(false);
                await MoveAsync(context.StepReagents.Where(row => row.StepClientId == duplicate), row => row.StepClientId = id, cancellationToken)
                    .ConfigureAwait(false);
                await MoveAsync(context.TimeKeepers.Where(row => row.StepClientId == duplicate), row => row.StepClientId = id, cancellationToken)
                    .ConfigureAwait(false);
                await MoveAsync(
                    context.Sessions.Where(row => row.LastViewedStepClientId == duplicate),
                    row => row.LastViewedStepClientId = id,
                    cancellationToken).ConfigureAwait(false);
                break;
            case CachedSession:
                await MoveAsync(context.StepAnnotations.Where(row => row.SessionClientId == duplicate), row => row.SessionClientId = id, cancellationToken)
                    .ConfigureAwait(false);
                await MoveAsync(context.SessionAnnotations.Where(row => row.SessionClientId == duplicate), row => row.SessionClientId = id, cancellationToken)
                    .ConfigureAwait(false);
                await MoveAsync(context.TimeKeepers.Where(row => row.SessionClientId == duplicate), row => row.SessionClientId = id, cancellationToken)
                    .ConfigureAwait(false);
                break;
            case CachedSessionAnnotation:
                await MoveMetadataLinkAsync(context, id, duplicate, cancellationToken).ConfigureAwait(false);
                break;
            case CachedProject:
                await MoveAsync(context.InstrumentJobs.Where(row => row.ProjectClientId == duplicate), row => row.ProjectClientId = id, cancellationToken)
                    .ConfigureAwait(false);
                await MoveAsync(context.TranscriptionTerms.Where(row => row.ProjectClientId == duplicate), row => row.ProjectClientId = id, cancellationToken)
                    .ConfigureAwait(false);
                break;
            case CachedInstrumentJob:
                await MoveAsync(
                    context.InstrumentJobNotes.Where(row => row.InstrumentJobClientId == duplicate),
                    row => row.InstrumentJobClientId = id,
                    cancellationToken).ConfigureAwait(false);
                await MoveAsync(
                    context.InstrumentJobAnnotations.Where(row => row.InstrumentJobClientId == duplicate),
                    row => row.InstrumentJobClientId = id,
                    cancellationToken).ConfigureAwait(false);
                await MoveAsync(
                    context.MetadataTables.Where(row => row.InstrumentJobClientId == duplicate),
                    row => row.InstrumentJobClientId = id,
                    cancellationToken).ConfigureAwait(false);
                break;
            case CachedReagent:
                await MoveAsync(context.StepReagents.Where(row => row.ReagentClientId == duplicate), row => row.ReagentClientId = id, cancellationToken)
                    .ConfigureAwait(false);
                await MoveAsync(context.StoredReagents.Where(row => row.ReagentClientId == duplicate), row => row.ReagentClientId = id, cancellationToken)
                    .ConfigureAwait(false);
                break;
            case CachedStoredReagent:
                await MoveAsync(
                    context.ReagentActions.Where(row => row.StoredReagentClientId == duplicate),
                    row => row.StoredReagentClientId = id,
                    cancellationToken).ConfigureAwait(false);
                break;
        }
    }

    private static async Task MoveMetadataLinkAsync(
        NotebookContext context, Guid kept, Guid duplicate, CancellationToken cancellationToken)
    {
        if (await context.SessionAnnotationMetadataLinks.FindAsync([duplicate], cancellationToken).ConfigureAwait(false) is not { } link)
        {
            return;
        }

        context.Remove(link);
        await SessionAnnotationMetadata.LinkTableAsync(context, kept, link.MetadataTableServerId, null, cancellationToken).ConfigureAwait(false);
    }

    private static async Task MoveAsync<TRow>(IQueryable<TRow> rows, Action<TRow> move, CancellationToken cancellationToken)
    {
        foreach (var row in await rows.ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            move(row);
        }
    }
}

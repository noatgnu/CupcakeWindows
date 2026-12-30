using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Sync;

internal static class OutboxParents
{
    public static async Task<bool> HasRejectedParentAsync(
        NotebookContext context, OutboxEntry entry, CancellationToken cancellationToken)
    {
        var parents = await FindAsync(context, entry, cancellationToken).ConfigureAwait(false);
        return parents.Count > 0 && await context.OutboxEntries
            .AnyAsync(
                other => other.Status == OutboxEntryStatus.Rejected && other.Id != entry.Id && parents.Contains(other.RelatedClientId),
                cancellationToken)
            .ConfigureAwait(false);
    }

    private static async Task<List<Guid>> FindAsync(NotebookContext context, OutboxEntry entry, CancellationToken cancellationToken)
    {
        var id = entry.RelatedClientId;
        return entry.OperationType switch
        {
            OutboxOperationType.CreateSection => await ParentsAsync<CachedProtocolSection>(row => [row.ProtocolClientId]).ConfigureAwait(false),
            OutboxOperationType.CreateStep => await ParentsAsync<CachedProtocolStep>(row => [row.SectionClientId]).ConfigureAwait(false),
            OutboxOperationType.CreateSession =>
                await ParentsAsync<CachedSession>(row => [.. row.ProtocolClientIds.Select(client => (Guid?)client)]).ConfigureAwait(false),
            OutboxOperationType.CreateStepReagent =>
                await ParentsAsync<CachedStepReagent>(row => [row.StepClientId, row.ReagentClientId]).ConfigureAwait(false),
            OutboxOperationType.CreateTextAnnotation
                or OutboxOperationType.CreateStepAudioAnnotation
                or OutboxOperationType.CreateStepImageAnnotation
                or OutboxOperationType.CreateStepVideoAnnotation
                or OutboxOperationType.CreateStepSketchAnnotation =>
                await ParentsAsync<CachedStepAnnotation>(row => [row.SessionClientId, row.StepClientId]).ConfigureAwait(false),
            OutboxOperationType.CreateSessionTextAnnotation
                or OutboxOperationType.CreateSessionAudioAnnotation
                or OutboxOperationType.CreateSessionImageAnnotation
                or OutboxOperationType.CreateSessionVideoAnnotation
                or OutboxOperationType.CreateSessionSketchAnnotation =>
                await ParentsAsync<CachedSessionAnnotation>(row => [row.SessionClientId]).ConfigureAwait(false),
            OutboxOperationType.CreateStoredReagent =>
                await ParentsAsync<CachedStoredReagent>(row => [row.ReagentClientId]).ConfigureAwait(false),
            OutboxOperationType.UpdateStoredReagent =>
                await ParentsAsync<CachedStoredReagent>(row => [row.ClientId, row.ReagentClientId]).ConfigureAwait(false),
            OutboxOperationType.CreateReagentAction =>
                await ParentsAsync<CachedReagentAction>(row => [row.StoredReagentClientId]).ConfigureAwait(false),
            OutboxOperationType.CreateInstrumentJob =>
                await ParentsAsync<CachedInstrumentJob>(row => [row.ProjectClientId]).ConfigureAwait(false),
            OutboxOperationType.SyncTimeKeeperAction =>
                await ParentsAsync<CachedTimeKeeper>(row => [row.SessionClientId, row.StepClientId]).ConfigureAwait(false),
            OutboxOperationType.CreateInstrumentJobTextNote or OutboxOperationType.CreateInstrumentJobFileNote =>
                await ParentsAsync<CachedInstrumentJobNote>(row => [row.InstrumentJobClientId]).ConfigureAwait(false),
            OutboxOperationType.CreateTranscriptionTerm =>
                await ParentsAsync<CachedTranscriptionTerm>(row => [row.ProjectClientId, row.ProtocolClientId]).ConfigureAwait(false),
            OutboxOperationType.SetSessionAnnotationMetadataValue
                or OutboxOperationType.UpdateStepAnnotationTranscription
                or OutboxOperationType.RequestStepAnnotationTranscription
                or OutboxOperationType.UpdateSessionAnnotationTranscription
                or OutboxOperationType.RequestSessionAnnotationTranscription
                or OutboxOperationType.UpdateInstrumentJobNoteTranscription
                or OutboxOperationType.RequestInstrumentJobNoteTranscription
                or OutboxOperationType.AttachLocalSdrfToJob => [id],
            _ => [],
        };

        async Task<List<Guid>> ParentsAsync<TRow>(Func<TRow, List<Guid?>> parents)
            where TRow : class, IServerLinked
        {
            var row = await context.Set<TRow>()
                .AsNoTracking()
                .FirstOrDefaultAsync(candidate => candidate.ClientId == id, cancellationToken)
                .ConfigureAwait(false);
            return row is null ? [] : [.. parents(row).OfType<Guid>()];
        }
    }
}

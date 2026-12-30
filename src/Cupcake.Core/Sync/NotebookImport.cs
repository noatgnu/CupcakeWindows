using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Sync;

public sealed class NotebookImport(Notebook source, Notebook target)
{
    public async Task<int> CountAsync(CancellationToken cancellationToken = default)
    {
        using var from = source.CreateContext();
        using var to = target.CreateContext();
        return (await LoadAsync(from, to, cancellationToken).ConfigureAwait(false)).Count;
    }

    public async Task ImportAsync(CancellationToken cancellationToken = default)
    {
        using var from = source.CreateContext();
        List<Record> records;
        using (var to = target.CreateContext())
        {
            records = await LoadAsync(from, to, cancellationToken).ConfigureAwait(false);
            await CopyReagentsAsync(from, to, records, cancellationToken).ConfigureAwait(false);
            foreach (var record in records)
            {
                await CopyAsync(from, to, record, cancellationToken).ConfigureAwait(false);
            }

            await to.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        from.AddRange(records.Select(record => new ImportedRecord { ClientId = record.Row.ClientId }));
        await from.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<List<Record>> LoadAsync(NotebookContext context, NotebookContext to, CancellationToken cancellationToken)
    {
        List<Record> records =
        [
            .. await NewAsync<CachedProtocol>(_ => OutboxOperationType.CreateProtocol).ConfigureAwait(false),
            .. await NewAsync<CachedProtocolSection>(_ => OutboxOperationType.CreateSection).ConfigureAwait(false),
            .. await NewAsync<CachedProtocolStep>(_ => OutboxOperationType.CreateStep).ConfigureAwait(false),
            .. await NewAsync<CachedSession>(_ => OutboxOperationType.CreateSession).ConfigureAwait(false),
            .. await NewAsync<CachedStepReagent>(_ => OutboxOperationType.CreateStepReagent).ConfigureAwait(false),
            .. await NewAsync<CachedStepAnnotation>(StepNoteOperation).ConfigureAwait(false),
            .. await NewAsync<CachedSessionAnnotation>(SessionNoteOperation).ConfigureAwait(false),
            .. await NewAsync<CachedProject>(_ => OutboxOperationType.CreateProject).ConfigureAwait(false),
            .. await NewAsync<CachedInstrumentJob>(_ => OutboxOperationType.CreateInstrumentJob).ConfigureAwait(false),
            .. await NewAsync<CachedInstrumentJobNote>(JobNoteOperation).ConfigureAwait(false),
            .. await NewAsync<CachedStoredReagent>(_ => OutboxOperationType.CreateStoredReagent).ConfigureAwait(false),
            .. await NewAsync<CachedReagentAction>(_ => OutboxOperationType.CreateReagentAction).ConfigureAwait(false),
            .. await NewAsync<CachedInstrumentUsage>(_ => OutboxOperationType.CreateInstrumentUsage).ConfigureAwait(false),
            .. await NewAsync<CachedFavouriteMetadataOption>(_ => OutboxOperationType.CreateFavouriteMetadataOption).ConfigureAwait(false),
            .. await NewAsync<CachedTranscriptionTerm>(_ => OutboxOperationType.CreateTranscriptionTerm).ConfigureAwait(false),
        ];
        var importable = new List<Record>();
        var importing = new HashSet<Guid>();
        foreach (var record in records)
        {
            if (await HasParentsAsync(to, record.Row, importing, cancellationToken).ConfigureAwait(false))
            {
                importable.Add(record);
                importing.Add(record.Row.ClientId);
            }
        }

        return importable;

        async Task<IEnumerable<Record>> NewAsync<TRow>(Func<TRow, OutboxOperationType> operation)
            where TRow : class, IServerLinked
        {
            var rows = await context.Set<TRow>()
                .AsNoTracking()
                .Where(row => row.ServerId == null && !context.ImportedRecords.Any(imported => imported.ClientId == row.ClientId))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            return rows.Select(row => new Record(row, operation(row)));
        }
    }

    private static async Task<bool> HasParentsAsync(
        NotebookContext to, IServerLinked row, HashSet<Guid> importing, CancellationToken cancellationToken)
    {
        foreach (var (type, id) in Parents(row))
        {
            if (id is { } parent
                && !importing.Contains(parent)
                && await to.FindAsync(type, [parent], cancellationToken).ConfigureAwait(false) is null)
            {
                return false;
            }
        }

        return true;
    }

    private static IEnumerable<(Type Type, Guid? Id)> Parents(IServerLinked row) => row switch
    {
        CachedProtocolSection section => [(typeof(CachedProtocol), section.ProtocolClientId)],
        CachedProtocolStep step => [(typeof(CachedProtocolSection), step.SectionClientId)],
        CachedSession session => session.ProtocolClientIds.Select(id => (typeof(CachedProtocol), (Guid?)id)),
        CachedStepReagent reagent => [(typeof(CachedProtocolStep), reagent.StepClientId)],
        CachedStepAnnotation note => [(typeof(CachedSession), note.SessionClientId), (typeof(CachedProtocolStep), note.StepClientId)],
        CachedSessionAnnotation note => [(typeof(CachedSession), note.SessionClientId)],
        CachedInstrumentJob job => [(typeof(CachedProject), job.ProjectClientId)],
        CachedInstrumentJobNote note => [(typeof(CachedInstrumentJob), note.InstrumentJobClientId)],
        CachedReagentAction action => [(typeof(CachedStoredReagent), action.StoredReagentClientId)],
        CachedTranscriptionTerm term =>
            [(typeof(CachedProject), term.ProjectClientId), (typeof(CachedProtocol), term.ProtocolClientId)],
        _ => [],
    };

    private static OutboxOperationType StepNoteOperation(CachedStepAnnotation note) => note switch
    {
        { PendingFileName: null } => OutboxOperationType.CreateTextAnnotation,
        { AnnotationType: "audio" } => OutboxOperationType.CreateStepAudioAnnotation,
        { AnnotationType: "video" } => OutboxOperationType.CreateStepVideoAnnotation,
        { AnnotationType: "sketch" } => OutboxOperationType.CreateStepSketchAnnotation,
        _ => OutboxOperationType.CreateStepImageAnnotation,
    };

    private static OutboxOperationType SessionNoteOperation(CachedSessionAnnotation note) => note switch
    {
        { PendingFileName: null } => OutboxOperationType.CreateSessionTextAnnotation,
        { AnnotationType: "audio" } => OutboxOperationType.CreateSessionAudioAnnotation,
        { AnnotationType: "video" } => OutboxOperationType.CreateSessionVideoAnnotation,
        { AnnotationType: "sketch" } => OutboxOperationType.CreateSessionSketchAnnotation,
        _ => OutboxOperationType.CreateSessionImageAnnotation,
    };

    private static OutboxOperationType JobNoteOperation(CachedInstrumentJobNote note) =>
        note.PendingFileName is null ? OutboxOperationType.CreateInstrumentJobTextNote : OutboxOperationType.CreateInstrumentJobFileNote;

    private static async Task CopyReagentsAsync(
        NotebookContext from, NotebookContext to, List<Record> records, CancellationToken cancellationToken)
    {
        var ids = records.Select(record => record.Row switch
        {
            CachedStepReagent row => row.ReagentClientId,
            CachedStoredReagent row => row.ReagentClientId,
            _ => null,
        }).OfType<Guid>().ToHashSet();
        var known = await to.Reagents.Where(row => ids.Contains(row.ClientId)).Select(row => row.ClientId).ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        ids.ExceptWith(known);
        to.AddRange(await from.Reagents.AsNoTracking().Where(row => ids.Contains(row.ClientId)).ToListAsync(cancellationToken).ConfigureAwait(false));
    }

    private static async Task CopyMetadataValuesAsync(
        NotebookContext from, NotebookContext to, Guid noteClientId, CancellationToken cancellationToken)
    {
        if (await from.SessionAnnotationMetadataLinks.FindAsync([noteClientId], cancellationToken).ConfigureAwait(false) is not { } link)
        {
            return;
        }

        foreach (var column in await from.MetadataColumns
            .AsNoTracking()
            .Where(column => column.MetadataTableServerId == link.MetadataTableServerId && column.Value != null)
            .OrderBy(column => column.ColumnPosition)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false))
        {
            await SessionAnnotationMetadata.RecordValueAsync(to, noteClientId, column.Name, column.Value!, cancellationToken).ConfigureAwait(false);
            await to.EnqueueAsync(
                new SetSessionAnnotationMetadataValuePayload(column.Name, column.Value!), noteClientId, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task CopyAsync(NotebookContext from, NotebookContext to, Record record, CancellationToken cancellationToken)
    {
        var (row, operation) = record;
        if (await to.FindAsync(row.GetType(), [row.ClientId], cancellationToken).ConfigureAwait(false) is not null)
        {
            return;
        }

        if (row is IAnnotation { PendingFileName: { } fileName })
        {
            new PendingAttachments(target.Paths).CopyFrom(new PendingAttachments(source.Paths), fileName);
        }

        to.Add(row);
        await (row is CachedProtocol protocol
            ? to.EnqueueAsync(
                new CreateProtocolPayload(protocol.ProtocolTitle, protocol.ProtocolDescription, protocol.Enabled), row.ClientId, cancellationToken)
            : to.EnqueueAsync(operation, row.ClientId, cancellationToken)).ConfigureAwait(false);
        if (row is CachedSessionAnnotation)
        {
            await CopyMetadataValuesAsync(from, to, row.ClientId, cancellationToken).ConfigureAwait(false);
        }
    }

    private sealed record Record(IServerLinked Row, OutboxOperationType Operation);
}

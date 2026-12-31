using Cupcake.Core.Browsing;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Editing;

internal static class LocalRemoval
{
    public static async Task<IReadOnlyList<string>> SessionAsync(
        NotebookContext context, Guid sessionClientId, CancellationToken cancellationToken)
    {
        var stepNotes = await context.StepAnnotations
            .Where(row => row.SessionClientId == sessionClientId).ToListAsync(cancellationToken).ConfigureAwait(false);
        var sessionNotes = await context.SessionAnnotations
            .Where(row => row.SessionClientId == sessionClientId).ToListAsync(cancellationToken).ConfigureAwait(false);
        var timers = await context.TimeKeepers
            .Where(row => row.SessionClientId == sessionClientId).ToListAsync(cancellationToken).ConfigureAwait(false);
        IAnnotation[] notes = [.. stepNotes, .. sessionNotes];
        var files = await NotesAsync(context, notes, cancellationToken).ConfigureAwait(false);
        await QueuedAsync(context, [sessionClientId, .. timers.Select(row => row.ClientId)], cancellationToken).ConfigureAwait(false);
        context.RemoveRange(timers);
        context.RemoveRange(await context.CompletedItems
            .Where(row => row.SessionClientId == sessionClientId).ToListAsync(cancellationToken).ConfigureAwait(false));
        var sessions = await context.Sessions
            .Where(row => row.ClientId == sessionClientId).ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var serverId in sessions.Select(row => row.ServerId).OfType<long>())
        {
            context.RemoveRange(await context.StepVariations
                .Where(row => row.SessionServerId == serverId).ToListAsync(cancellationToken).ConfigureAwait(false));
            await FoldersAsync(context, serverId, cancellationToken).ConfigureAwait(false);
        }

        context.RemoveRange(sessions);
        return files;
    }

    public static async Task<IReadOnlyList<string>> ProtocolAsync(
        NotebookContext context, Guid protocolClientId, CancellationToken cancellationToken)
    {
        var sections = await context.ProtocolSections
            .Where(row => row.ProtocolClientId == protocolClientId)
            .Select(row => row.ClientId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var files = new List<string>();
        foreach (var section in sections)
        {
            files.AddRange(await SectionAsync(context, section, cancellationToken).ConfigureAwait(false));
        }

        await QueuedAsync(context, [protocolClientId], cancellationToken).ConfigureAwait(false);
        context.Remove(await context.RequireAsync<CachedProtocol>(protocolClientId, cancellationToken).ConfigureAwait(false));
        return files;
    }

    public static async Task<IReadOnlyList<string>> SectionAsync(
        NotebookContext context, Guid sectionClientId, CancellationToken cancellationToken)
    {
        var steps = await context.ProtocolSteps
            .Where(row => row.SectionClientId == sectionClientId)
            .Select(row => row.ClientId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var files = await StepsAsync(context, steps, cancellationToken).ConfigureAwait(false);
        await QueuedAsync(context, [sectionClientId], cancellationToken).ConfigureAwait(false);
        context.Remove(await context.RequireAsync<CachedProtocolSection>(sectionClientId, cancellationToken).ConfigureAwait(false));
        return files;
    }

    public static async Task<IReadOnlyList<string>> StepsAsync(
        NotebookContext context, List<Guid> stepClientIds, CancellationToken cancellationToken)
    {
        var notes = await context.StepAnnotations
            .Where(row => stepClientIds.Contains(row.StepClientId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        var timers = await context.TimeKeepers
            .Where(row => row.StepClientId != null && stepClientIds.Contains(row.StepClientId.Value)).ToListAsync(cancellationToken).ConfigureAwait(false);
        var reagents = await context.StepReagents
            .Where(row => stepClientIds.Contains(row.StepClientId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        List<Guid> items = [.. stepClientIds, .. reagents.Select(row => row.ClientId)];
        var files = await NotesAsync(context, notes, cancellationToken).ConfigureAwait(false);
        await QueuedAsync(context, [.. items, .. timers.Select(row => row.ClientId)], cancellationToken).ConfigureAwait(false);
        context.RemoveRange(timers);
        context.RemoveRange(reagents);
        context.RemoveRange(await context.CompletedItems
            .Where(row => items.Contains(row.ItemClientId)).ToListAsync(cancellationToken).ConfigureAwait(false));
        context.RemoveRange(await context.ProtocolSteps
            .Where(row => stepClientIds.Contains(row.ClientId)).ToListAsync(cancellationToken).ConfigureAwait(false));
        return files;
    }

    public static async Task StoredReagentsAsync(NotebookContext context, List<Guid> clientIds, CancellationToken cancellationToken)
    {
        var rows = await context.StoredReagents
            .Where(row => clientIds.Contains(row.ClientId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        var actions = await context.ReagentActions
            .Where(row => clientIds.Contains(row.StoredReagentClientId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        var serverIds = rows.Select(row => row.ServerId).OfType<long>().ToList();
        await QueuedAsync(context, [.. clientIds, .. actions.Select(row => row.ClientId)], cancellationToken).ConfigureAwait(false);
        context.RemoveRange(actions);
        context.RemoveRange(await context.StoredReagentAnnotations
            .Where(row => serverIds.Contains(row.StoredReagentServerId)).ToListAsync(cancellationToken).ConfigureAwait(false));
        context.RemoveRange(await context.ReagentSubscriptions
            .Where(row => serverIds.Contains(row.StoredReagentServerId)).ToListAsync(cancellationToken).ConfigureAwait(false));
        context.RemoveRange(rows);
    }

    public static async Task LocationAsync(NotebookContext context, long serverId, CancellationToken cancellationToken)
    {
        var inside = (await StorageTree.LoadAsync(context, cancellationToken).ConfigureAwait(false)).Inside(serverId).ToList();
        var stored = await context.StoredReagents
            .Where(row => row.StorageObjectServerId != null && inside.Contains(row.StorageObjectServerId.Value))
            .Select(row => row.ClientId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        await StoredReagentsAsync(context, stored, cancellationToken).ConfigureAwait(false);
        context.RemoveRange(await context.StorageObjects
            .Where(row => inside.Contains(row.ServerId)).ToListAsync(cancellationToken).ConfigureAwait(false));
    }

    public static async Task InstrumentAsync(NotebookContext context, long serverId, CancellationToken cancellationToken)
    {
        var bookings = await context.InstrumentUsages
            .Where(row => row.InstrumentServerId == serverId).ToListAsync(cancellationToken).ConfigureAwait(false);
        await QueuedAsync(context, [.. bookings.Select(row => row.ClientId)], cancellationToken).ConfigureAwait(false);
        context.RemoveRange(bookings);
        context.RemoveRange(await context.MaintenanceLogs
            .Where(row => row.InstrumentServerId == serverId).ToListAsync(cancellationToken).ConfigureAwait(false));
        foreach (var job in await context.InstrumentJobs
            .Where(row => row.InstrumentServerId == serverId).ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            job.InstrumentServerId = null;
        }

        context.RemoveRange(await context.Instruments
            .Where(row => row.ServerId == serverId).ToListAsync(cancellationToken).ConfigureAwait(false));
    }

    public static async Task<IReadOnlyList<string>> ProjectAsync(
        NotebookContext context, Guid clientId, CancellationToken cancellationToken)
    {
        var project = await context.RequireAsync<CachedProject>(clientId, cancellationToken).ConfigureAwait(false);
        var terms = await context.TranscriptionTerms
            .Where(row => row.ProjectClientId == clientId || (row.ProjectServerId != null && row.ProjectServerId == project.ServerId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        await QueuedAsync(context, [clientId, .. terms.Select(row => row.ClientId)], cancellationToken).ConfigureAwait(false);
        foreach (var job in await context.InstrumentJobs
            .Where(row => row.ProjectClientId == clientId).ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            job.ProjectClientId = null;
        }

        context.RemoveRange(terms);
        context.Remove(project);
        return [];
    }

    public static async Task StepReagentAsync(NotebookContext context, Guid clientId, CancellationToken cancellationToken)
    {
        await QueuedAsync(context, [clientId], cancellationToken).ConfigureAwait(false);
        context.RemoveRange(await context.CompletedItems
            .Where(row => row.ItemClientId == clientId).ToListAsync(cancellationToken).ConfigureAwait(false));
        context.Remove(await context.RequireAsync<CachedStepReagent>(clientId, cancellationToken).ConfigureAwait(false));
    }

    public static async Task<IReadOnlyList<string>> NotesAsync(
        NotebookContext context, IReadOnlyCollection<IAnnotation> notes, CancellationToken cancellationToken)
    {
        var ids = notes.Select(note => note.ClientId).ToList();
        await QueuedAsync(context, ids, cancellationToken).ConfigureAwait(false);
        context.RemoveRange(await context.SessionAnnotationMetadataLinks
            .Where(row => ids.Contains(row.SessionAnnotationClientId)).ToListAsync(cancellationToken).ConfigureAwait(false));
        context.RemoveRange(await context.TranscriptionJobs
            .Where(row => ids.Contains(row.AnnotationClientId)).ToListAsync(cancellationToken).ConfigureAwait(false));
        context.RemoveRange(notes);
        return [.. notes.Select(note => note.PendingFileName).OfType<string>()];
    }

    private static async Task FoldersAsync(NotebookContext context, long sessionServerId, CancellationToken cancellationToken)
    {
        var folders = await context.AnnotationFolders.ToListAsync(cancellationToken).ConfigureAwait(false);
        var inside = folders.Where(row => row.SessionServerId == sessionServerId).Select(row => row.ServerId).ToHashSet();
        while (folders.Where(row => row.ParentFolderServerId is { } parent && inside.Contains(parent)).Count(row => inside.Add(row.ServerId)) > 0)
        {
        }

        context.RemoveRange(await context.FolderAnnotations
            .Where(row => inside.Contains(row.FolderServerId)).ToListAsync(cancellationToken).ConfigureAwait(false));
        context.RemoveRange(folders.Where(row => inside.Contains(row.ServerId)));
    }

    private static async Task QueuedAsync(NotebookContext context, List<Guid> clientIds, CancellationToken cancellationToken) =>
        context.RemoveRange(await context.OutboxEntries
            .Where(entry => clientIds.Contains(entry.RelatedClientId)).ToListAsync(cancellationToken).ConfigureAwait(false));
}

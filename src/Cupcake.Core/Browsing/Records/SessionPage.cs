using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Networking;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Browsing.Records;

internal sealed class SessionPage(BrowseSource source, Guid clientId) : RecordPage(source)
{
    internal const string View = "view";
    internal const string ProtocolChoice = "protocol";
    internal const string HidesScratched = "hidesScratched";
    private const int NotesView = 1;
    private const int FoldersView = 2;
    private readonly NoteItems notes = new(source);

    public override async Task RefreshAsync(DetailChoices choices, bool includesNotes, CancellationToken cancellationToken = default)
    {
        if (Source.Sync is not { } sync)
        {
            return;
        }

        if (choices.Get(View) != FoldersView)
        {
            await sync.Records.SessionAsync(clientId, includesNotes, cancellationToken).ConfigureAwait(false);
            return;
        }

        var serverId = await Source.ReadAsync(
            (context, _) => context.Sessions.Where(row => row.ClientId == clientId).Select(row => row.ServerId).FirstOrDefaultAsync(cancellationToken),
            cancellationToken).ConfigureAwait(false);
        if (serverId is { } id)
        {
            await sync.Records.SessionFoldersAsync(id, cancellationToken).ConfigureAwait(false);
        }
    }

    internal static async Task<IReadOnlyList<CachedProtocol>> ProtocolsAsync(
        NotebookContext context, CachedSession session, CancellationToken cancellationToken)
    {
        var serverIds = session.ProtocolServerIds.Select(id => (long?)id).ToList();
        var clientIds = session.ProtocolClientIds;
        var protocols = await context.Protocols
            .Where(row => serverIds.Contains(row.ServerId) || clientIds.Contains(row.ClientId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return
        [
            .. protocols
                .OrderBy(row => serverIds.IndexOf(row.ServerId) is >= 0 and var index ? index : serverIds.Count + clientIds.IndexOf(row.ClientId)),
        ];
    }

    private protected override async Task<DetailPage?> ReadAsync(
        NotebookContext context, Viewer viewer, DetailChoices choices, CancellationToken cancellationToken)
    {
        if (await context.Sessions.FirstOrDefaultAsync(row => row.ClientId == clientId, cancellationToken).ConfigureAwait(false) is not { } session)
        {
            return null;
        }

        var protocols = await ProtocolsAsync(context, session, cancellationToken).ConfigureAwait(false);
        var view = Math.Min(choices.Get(View), session.ServerId is null ? NotesView : FoldersView);
        var selected = Math.Min(choices.Get(ProtocolChoice), Math.Max(protocols.Count - 1, 0));
        var hidesScratched = choices.IsOn(HidesScratched);
        var sections = view switch
        {
            NotesView => await NotesAsync(context, hidesScratched, cancellationToken).ConfigureAwait(false),
            FoldersView => await FoldersAsync(context, session.ServerId, cancellationToken).ConfigureAwait(false),
            _ => await StepsAsync(context, session, protocols.ElementAtOrDefault(selected), hidesScratched, cancellationToken).ConfigureAwait(false),
        };
        var options = new List<DetailChoice>
        {
            new(View, "Show", session.ServerId is null ? ["Protocol", "Notes"] : ["Protocol", "Notes", "Folders"], view),
        };
        if (view == 0 && protocols.Count > 1)
        {
            options.Add(new DetailChoice(ProtocolChoice, "Protocol", [.. protocols.Select(row => row.ProtocolTitle)], selected));
        }

        if (view != FoldersView)
        {
            options.Add(new DetailChoice(HidesScratched, "Hide crossed-out notes", [], hidesScratched ? 1 : 0));
        }

        return new DetailPage(string.IsNullOrWhiteSpace(session.Name) ? "Untitled Session" : session.Name, [.. sections])
        {
            Badges =
            [
                new Badge(Labels.Status(session.Status)),
                .. viewer.Role(session.OwnerServerId, session.EditorServerIds, session.ViewerServerIds),
                .. Source.SyncState(session.ServerId),
                .. protocols.Any(row => row.MissingSince is not null) || protocols.Count < session.ProtocolServerIds.Count
                    ? new[] { new Badge("Missing protocols", BadgeTone.Caution) }
                    : [],
            ],
            Choices = [.. options],
        };
    }

    private async Task<List<DetailSection>> StepsAsync(
        NotebookContext context, CachedSession session, CachedProtocol? protocol, bool hidesScratched, CancellationToken cancellationToken)
    {
        if (protocol is null)
        {
            return [new DetailSection("Steps", []) { EmptyMessage = "This session has no protocol on this computer." }];
        }

        var steps = await StepItems.LoadAsync(context, protocol.ClientId, cancellationToken).ConfigureAwait(false);
        var written = await context.StepAnnotations
            .Where(row => row.SessionClientId == clientId && !(hidesScratched && row.Scratched))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var bookings = await notes.BookingsAsync(context, written.Select(row => row.InstrumentUsageServerId), cancellationToken).ConfigureAwait(false);
        var notesByStep = written.OrderByDescending(row => ApiDate.Parse(row.CreatedAt)).ToLookup(row => row.StepClientId);
        var timers = (await context.TimeKeepers.Where(row => row.SessionClientId == clientId && row.StepClientId != null)
            .ToListAsync(cancellationToken).ConfigureAwait(false)).ToLookup(row => row.StepClientId!.Value);
        var variations = (await context.StepVariations.Where(row => row.SessionServerId == session.ServerId && row.SessionServerId != null)
            .ToListAsync(cancellationToken).ConfigureAwait(false)).ToLookup(row => row.StepServerId);
        if (steps.Sections.Count == 0)
        {
            return [new DetailSection(protocol.ProtocolTitle, []) { EmptyMessage = "This protocol has no sections." }];
        }

        var number = 0;
        return
        [
            .. steps.Sections.Select(section => new DetailSection(
                StepItems.TitleOf(section), [.. StepItems.StepsOf(section).SelectMany(step => ItemsFor(step, ++number))])
            {
                EmptyMessage = "This section has no steps.",
            }),
        ];

        IEnumerable<DetailItem> ItemsFor(CachedProtocolStep step, int position) =>
        [
            steps.ItemFor(step, position) with
            {
                Timer = timers[step.ClientId].FirstOrDefault() is { } timer ? StepTimer.From(timer) : null,
                Variations =
                [
                    .. variations[step.ServerId ?? 0].Select(row =>
                        $"Variation: {row.VariationDescription} ({Durations.Compact(row.VariationDuration)})"),
                ],
            },
            .. notesByStep[step.ClientId].Select(row => notes.From(row, bookings)),
        ];
    }

    private async Task<List<DetailSection>> NotesAsync(NotebookContext context, bool hidesScratched, CancellationToken cancellationToken)
    {
        var rows = await context.SessionAnnotations.Where(row => row.SessionClientId == clientId).ToListAsync(cancellationToken).ConfigureAwait(false);
        var shown = rows.Where(row => !hidesScratched || !row.Scratched).OrderByDescending(row => ApiDate.Parse(row.CreatedAt));
        return
        [
            new DetailSection("Session Notes", [.. shown.Select(notes.From)])
            {
                EmptyMessage = rows.Count == 0 ? "No notes yet." : "All notes are crossed out.",
            },
        ];
    }

    private static async Task<List<DetailSection>> FoldersAsync(NotebookContext context, long? serverId, CancellationToken cancellationToken)
    {
        var folders = await context.AnnotationFolders
            .Where(row => row.SessionServerId == serverId && serverId != null)
            .OrderBy(row => row.FolderName)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return [new DetailSection("Folders", [.. folders.Select(FolderPage.LinkTo)]) { EmptyMessage = "No folders on this computer." }];
    }
}

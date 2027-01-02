using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Editing;
using Cupcake.Core.Networking;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Browsing.Records;

internal sealed class SessionPage(BrowseSource source, Guid clientId, Guid? onlyStep = null) : NotebookPage(source)
{
    internal const string View = "view";
    internal const string ProtocolChoice = "protocol";
    internal const string HidesScratched = "hidesScratched";
    private const int NotesView = 1;
    private const int FoldersView = 2;
    private readonly NoteItems notes = new(source);

    public override IReadOnlyList<LiveTopic> Topics => [LiveTopic.Timers, LiveTopic.Notifications];

    public override async Task<bool> FollowAsync(LiveEvent change, CancellationToken cancellationToken = default)
    {
        if (Source.Sync is not { } sync || change is LiveEvent.TaskChanged or LiveEvent.TableChanged
            || await SessionIdAsync(cancellationToken).ConfigureAwait(false) is not { } session)
        {
            return false;
        }

        if (change is LiveEvent.TranscriptChanged transcript)
        {
            var known = await sync.Records.SessionNotesAsync(session, cancellationToken).ConfigureAwait(false);
            if (!known.TryGetValue(transcript.AnnotationServerId, out var note))
            {
                return false;
            }

            notes.Transcribing = transcript.State == TranscriptState.Started
                ? notes.Transcribing.Append(note).ToHashSet()
                : notes.Transcribing.Where(other => other != note).ToHashSet();
            return true;
        }

        if (change is LiveEvent.TimerChanged timer && timer.SessionServerId != session)
        {
            return false;
        }

        await sync.Records.TimersAsync(clientId, cancellationToken).ConfigureAwait(false);
        if (change is LiveEvent.Connected && notes.Transcribing.Count > 0)
        {
            await sync.Records.SessionNotesAsync(session, cancellationToken).ConfigureAwait(false);
            notes.Transcribing = new HashSet<(NoteKind, long)>();
        }

        return true;
    }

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

        if (await SessionIdAsync(cancellationToken).ConfigureAwait(false) is { } id)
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

    private Task<long?> SessionIdAsync(CancellationToken cancellationToken) => Source.ReadAsync(
        (context, _) => context.Sessions.Where(row => row.ClientId == clientId).Select(row => row.ServerId).FirstOrDefaultAsync(cancellationToken),
        cancellationToken);

    private protected override async Task<DetailPage?> ReadAsync(
        NotebookContext context, Viewer viewer, DetailChoices choices, CancellationToken cancellationToken)
    {
        if (await context.Sessions.FirstOrDefaultAsync(row => row.ClientId == clientId, cancellationToken).ConfigureAwait(false) is not { } session)
        {
            return null;
        }

        var name = string.IsNullOrWhiteSpace(session.Name) ? "Untitled Session" : session.Name;
        if (onlyStep is { } stepId)
        {
            return await StepAsync(context, viewer, session, name, stepId, choices.IsOn(HidesScratched), cancellationToken).ConfigureAwait(false);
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
            options.Add(ScratchedChoice(hidesScratched));
        }

        return new DetailPage(name, [.. sections])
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
            Edits = EditsFor(session, viewer),
        };
    }

    private static DetailChoice ScratchedChoice(bool hidesScratched) => new(HidesScratched, "Hide crossed-out notes", [], hidesScratched ? 1 : 0);

    private RowList<EditOption> EditsFor(CachedSession session, Viewer viewer) =>
    [
        new EditOption("Edit Session", new RecordEdit.EditSession(clientId)),
        .. Source.Sync is not null && session.ServerId is not null && session.OwnerServerId is { } owner && owner == viewer.UserId
            ? new[] { new EditOption("Manage Access", new RecordEdit.ManageAccess(new RecordLink.Session(clientId))) }
            : [],
        .. Source.Sync is not null && session.ServerId is not null
            ? new[] { new EditOption("Export to protocols.io", new RecordEdit.ExportSessionToProtocolsIo(clientId)) }
            : [],
        new EditOption("Delete Session", new RecordEdit.DeleteSession(clientId)) { IsDestructive = true },
    ];

    private async Task<DetailPage?> StepAsync(
        NotebookContext context, Viewer viewer, CachedSession session, string name, Guid stepId, bool hidesScratched, CancellationToken cancellationToken)
    {
        if (await StepItems.ProtocolOfAsync(context, stepId, cancellationToken).ConfigureAwait(false) is not { } protocol)
        {
            return null;
        }

        var sections = await StepsAsync(context, session, protocol, hidesScratched, cancellationToken).ConfigureAwait(false);
        var number = sections.SelectMany(section => section.Items).OfType<StepItem>().Single().Number;
        return new DetailPage(StepItems.WindowTitle(number, name), [.. sections])
        {
            Choices = [ScratchedChoice(hidesScratched)],
            Edits = EditsFor(session, viewer),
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
        var done = (await context.CompletedItems.Where(row => row.SessionClientId == clientId)
            .Select(row => row.ItemClientId).ToListAsync(cancellationToken).ConfigureAwait(false)).ToHashSet();
        if (steps.Sections.Count == 0)
        {
            return [new DetailSection(protocol.ProtocolTitle, []) { EmptyMessage = "This protocol has no sections." }];
        }

        var number = 0;
        return
        [
            .. steps.Sections
                .Select(section => (Section: section, Steps: StepItems.StepsOf(section).Select(step => (Step: step, Number: ++number)).ToList()))
                .ToList()
                .Where(row => onlyStep is null || row.Steps.Any(entry => entry.Step.ClientId == onlyStep))
                .Select(row => new DetailSection(
                    StepItems.TitleOf(row.Section),
                    [.. row.Steps.Where(entry => onlyStep is null || entry.Step.ClientId == onlyStep).SelectMany(entry => ItemsFor(entry.Step, entry.Number))])
                {
                    EmptyMessage = "This section has no steps.",
                }),
        ];

        IEnumerable<DetailItem> ItemsFor(CachedProtocolStep step, int position) =>
        [
            steps.ItemFor(step, position, done.Contains, item => MarkOption(step.ClientId, item, done.Contains(item))) with
            {
                IsDone = done.Contains(step.ClientId),
                IsLastViewed = onlyStep is null && session.LastViewedStepClientId == step.ClientId,
                Window = onlyStep is null ? new RecordLink.SessionStep(clientId, step.ClientId) : null,
                Timer = timers[step.ClientId].FirstOrDefault() is { } timer ? StepTimer.From(timer) : null,
                Variations =
                [
                    .. variations[step.ServerId ?? 0].Select(row =>
                        new StepLine($"Variation: {row.VariationDescription} ({Durations.Compact(row.VariationDuration)})")
                        {
                            Edit = Source.Sync is null
                                ? null
                                : new EditOption("Delete Variation", new RecordEdit.DeleteVariation(row.ServerId)) { IsDestructive = true },
                        }),
                ],
                Edits =
                [
                    MarkOption(step.ClientId, step.ClientId, done.Contains(step.ClientId)) with { IsPrimary = true },
                    .. TimerEdits(step, timers[step.ClientId].FirstOrDefault()),
                    .. NoteEdits(step.ClientId, session.ServerId is not null && step.ServerId is not null),
                ],
            },
            .. notesByStep[step.ClientId].Select(row => notes.From(row, bookings)),
        ];
    }

    private EditOption MarkOption(Guid step, Guid item, bool isDone) =>
        new(isDone ? "Mark Not Done" : "Mark Done", new RecordEdit.MarkDone(clientId, item, step, !isDone));

    private IEnumerable<EditOption> TimerEdits(CachedProtocolStep step, CachedTimeKeeper? timer)
    {
        if (timer is null && step.StepDuration is not > 0)
        {
            return [];
        }

        var isRunning = timer is { Started: true };
        return
        [
            Option(isRunning ? TimeKeeperAction.Stop : TimeKeeperAction.Start) with { IsPrimary = true },
            .. timer is null ? [] : new[] { Option(TimeKeeperAction.Reset) },
        ];

        EditOption Option(TimeKeeperAction action) => new($"{action} Timer", new RecordEdit.ChangeTimer(clientId, step.ClientId, action));
    }

    private IEnumerable<EditOption> NoteEdits(Guid? step, bool isOnServer)
    {
        (NoteInput Input, string Label)[] inputs =
        [
            (NoteInput.Text, "Add Note"),
            (NoteInput.Photo, "Add Photo"),
            (NoteInput.Video, "Add Video"),
            (NoteInput.Audio, "Add Recording"),
            (NoteInput.Sketch, "Add Sketch"),
            (NoteInput.Calculator, "Add Calculation"),
            (NoteInput.MolarityCalculator, "Add Molarity Calculation"),
            (NoteInput.Booking, "Book Instrument"),
        ];
        var isOnline = Source.Sync is not null && isOnServer;
        return
        [
            .. inputs
                .Where(entry => entry.Input switch
                {
                    NoteInput.Calculator or NoteInput.MolarityCalculator => step is not null,
                    NoteInput.Booking => step is not null && isOnline,
                    _ => true,
                })
                .Select(entry => new EditOption(entry.Label, new RecordEdit.AddNote(clientId, step, entry.Input))
                {
                    IsPrimary = entry.Input == NoteInput.Text,
                }),
            .. step is { } id && isOnline
                ? new[] { new EditOption("Add Variation", new RecordEdit.AddVariation(clientId, id)) }
                : [],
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
                Edits = [.. NoteEdits(null, isOnServer: false)],
            },
        ];
    }

    private async Task<List<DetailSection>> FoldersAsync(NotebookContext context, long? serverId, CancellationToken cancellationToken)
    {
        var folders = await context.AnnotationFolders
            .Where(row => row.SessionServerId == serverId && serverId != null)
            .OrderBy(row => row.FolderName)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return
        [
            new DetailSection("Folders", [.. folders.Select(FolderPage.LinkTo)])
            {
                EmptyMessage = "No folders on this computer.",
                Edits = Source.Sync is null || serverId is null
                    ? []
                    : [new EditOption("New Folder", new RecordEdit.NewFolder(serverId, null)) { IsPrimary = true }],
            },
        ];
    }
}

using System.Globalization;
using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Editing;
using Cupcake.Core.Metadata.Documents;
using Cupcake.Core.Networking;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Browsing.Records;

internal sealed class JobPage(BrowseSource source, Guid clientId) : NotebookPage(source)
{
    internal const string ShowsCrossedOut = "showsCrossedOut";
    private readonly NoteItems notes = new(source);

    public override Task RefreshAsync(DetailChoices choices, bool includesNotes, CancellationToken cancellationToken = default) =>
        Source.Sync?.Records.JobAsync(clientId, cancellationToken) ?? Task.CompletedTask;

    public override IReadOnlyList<LiveTopic> Topics => [LiveTopic.Notifications];

    public override SdrfDocuments? Documents => Source.Documents;

    public override async Task<bool> FollowAsync(LiveEvent change, CancellationToken cancellationToken = default)
    {
        if (Source.Sync is { } connected && change is LiveEvent.Connected && notes.Transcribing.Count > 0)
        {
            await connected.Records.JobAsync(clientId, cancellationToken).ConfigureAwait(false);
            notes.Transcribing = new HashSet<(NoteKind, long)>();
            return true;
        }

        if (Source.Sync is not { } sync || change is not LiveEvent.TranscriptChanged transcript)
        {
            return false;
        }

        var found = await Source.ReadAsync(
            async (context, _) => await context.InstrumentJobNotes
                .Where(row => row.InstrumentJobClientId == clientId && row.AnnotationServerId == transcript.AnnotationServerId && row.ServerId != null)
                .Join(
                    context.InstrumentJobs,
                    note => note.InstrumentJobClientId,
                    job => job.ClientId,
                    (note, job) => new { Note = note.ServerId!.Value, Job = job.ServerId })
                .FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
        if (found?.Job is not { } jobId)
        {
            return false;
        }

        var note = (NoteKind.Job, found.Note);
        if (transcript.State == TranscriptState.Started)
        {
            notes.Transcribing = notes.Transcribing.Append(note).ToHashSet();
            return true;
        }

        notes.Transcribing = notes.Transcribing.Where(other => other != note).ToHashSet();
        await sync.Records.JobNotesAsync(clientId, jobId, cancellationToken).ConfigureAwait(false);
        return true;
    }

    private protected override async Task<DetailPage?> ReadAsync(
        NotebookContext context, Viewer viewer, DetailChoices choices, CancellationToken cancellationToken)
    {
        if (await context.InstrumentJobs.FirstOrDefaultAsync(row => row.ClientId == clientId, cancellationToken).ConfigureAwait(false)
            is not { } job)
        {
            return null;
        }

        var project = await context.Projects.FirstOrDefaultAsync(row => row.ClientId == job.ProjectClientId, cancellationToken).ConfigureAwait(false);
        var instrument = await context.Instruments.FirstOrDefaultAsync(row => row.ServerId == job.InstrumentServerId, cancellationToken)
            .ConfigureAwait(false);
        var group = await context.LabGroups.FirstOrDefaultAsync(row => row.ServerId == job.LabGroupServerId, cancellationToken).ConfigureAwait(false);
        var rights = JobRights.Of(job, viewer);
        var canEdit = rights.CanEdit && Source.Sync is not null;
        var showsCrossedOut = choices.IsOn(ShowsCrossedOut);
        return new DetailPage(
            Labels.JobName(job.JobName),
            [
                new DetailSection("Info", [
                    new FieldItem("Type", Labels.Status(job.JobType)),
                    new FieldItem("Status", Labels.Status(job.Status)),
                    .. project is null
                        ? new DetailItem[] { new FieldItem("Project", "None") }
                        : [new LinkItem(project.ProjectName, new RecordLink.Project(project.ClientId)) { Detail = "Project", Badges = [.. Badge.For(project)] }],
                    .. instrument is null
                        ? new DetailItem[] { new FieldItem("Instrument", "None") }
                        : [new LinkItem(instrument.InstrumentName, new RecordLink.Instrument(instrument.ServerId)) { Detail = "Instrument" }],
                    new FieldItem("Requested by", job.OwnerUsername ?? "You"),
                    new FieldItem("Created", Source.Moments.Absolute(job.CreatedAt)),
                    .. Optional("Submitted", Source.Moments.Absolute(job.SubmittedAt)),
                    .. Optional("Completed", Source.Moments.Absolute(job.CompletedAt)),
                ]),
                new DetailSection("Funding", [
                    new FieldItem("Funder", TextOr(job.Funder, "None")),
                    new FieldItem("Cost Center", TextOr(job.CostCenter, "None")),
                ]) { Edits = canEdit ? [new EditOption("Edit Funding", new RecordEdit.EditJobFunding(clientId)) { IsPrimary = true }] : [] },
                new DetailSection("Assignment", [
                    new FieldItem("Lab Group", group?.Name ?? "None"),
                    new FieldItem("Staff", job.StaffUsernames.Count > 0 ? string.Join(", ", job.StaffUsernames) : "None"),
                ]) { Edits = canEdit ? [.. AssignmentEdits(job)] : [] },
                await MetadataAsync(context, job, canEdit, cancellationToken).ConfigureAwait(false),
                await BookingsAsync(context, canEdit && await CanBookAsync(context, job, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false),
                await NotesAsync(context, showsCrossedOut, rights.CanAddNotes, cancellationToken).ConfigureAwait(false),
            ])
        {
            Edits = [.. EditsFor(job, rights, canEdit)],
            Badges = [new Badge(Labels.Status(job.Status)), .. Source.SyncState(job.ServerId)],
            Choices = [new DetailChoice(ShowsCrossedOut, "Show crossed-out notes", [], showsCrossedOut ? 1 : 0)],
        };
    }

    private static IEnumerable<FieldItem> Optional(string label, string value) => value.Length > 0 ? [new FieldItem(label, value)] : [];

    private static IEnumerable<EditOption> AssignmentEdits(CachedInstrumentJob job)
    {
        yield return new EditOption("Change Lab Group", new RecordEdit.ChangeJobLabGroup(job.ClientId)) { IsPrimary = true };
        if (job.LabGroupServerId is not null)
        {
            yield return new EditOption("Assign Staff", new RecordEdit.AssignJobStaff(job.ClientId)) { IsPrimary = true };
        }
    }

    private static Task<bool> CanBookAsync(NotebookContext context, CachedInstrumentJob job, CancellationToken cancellationToken) =>
        job.MetadataTableServerId is null || job.LabGroupServerId is null
            ? Task.FromResult(false)
            : context.LabGroups.AnyAsync(row => row.ServerId == job.LabGroupServerId, cancellationToken);

    private static string TextOr(string? value, string fallback) => string.IsNullOrWhiteSpace(value) ? fallback : value;

    private static string Number(int value) => value.ToString(CultureInfo.CurrentCulture);

    private IEnumerable<EditOption> EditsFor(CachedInstrumentJob job, JobRights rights, bool canEdit)
    {
        var isConnected = Source.Sync is not null;
        if (rights.CanSubmit && isConnected)
        {
            yield return new EditOption("Submit Job", new RecordEdit.SubmitJob(clientId)) { IsPrimary = true };
        }

        if (canEdit)
        {
            yield return new EditOption("Edit Job Details", new RecordEdit.EditJob(clientId));
        }

        if (canEdit || job.ServerId is null)
        {
            yield return new EditOption("Change Project", new RecordEdit.ChangeJobProject(clientId));
        }

        if (rights.CanCancel && isConnected)
        {
            yield return new EditOption("Cancel Job", new RecordEdit.CancelJob(clientId)) { IsDestructive = true };
        }
    }

    private static DetailSection Waiting(SdrfDocument document) => new("Metadata Table", [
        new FieldItem("Name", document.Name),
        new FieldItem("Status", "Waiting to attach", BadgeTone.Caution),
        new FieldItem("Samples", Number(document.SampleCount)),
        new FieldItem("Columns", Number(document.Columns.Count)),
        new FieldItem("Required Empty Cells", Number(document.EmptyRequiredCells), document.EmptyRequiredCells > 0 ? BadgeTone.Caution : BadgeTone.Good),
    ])
    {
        Edits = [new EditOption("Open Pending SDRF Editor", new RecordEdit.OpenSdrfDocument(document.Id)) { IsPrimary = true }],
    };

    private async Task<DetailSection> MetadataAsync(
        NotebookContext context, CachedInstrumentJob job, bool canEdit, CancellationToken cancellationToken)
    {
        if (Source.Documents?.WaitingFor(job.ClientId) is { } waiting)
        {
            return Waiting(waiting);
        }

        var table = await context.MetadataTables.FirstOrDefaultAsync(row => row.ServerId == job.MetadataTableServerId, cancellationToken)
            .ConfigureAwait(false);
        if (table is null)
        {
            return new DetailSection("Metadata Table", [])
            {
                EmptyMessage = job.MetadataTableServerId is null ? "No metadata table." : "The metadata table isn't on this computer yet.",
                Edits = canEdit && job.MetadataTableServerId is null
                    ? [new EditOption("Create from Template", new RecordEdit.CreateMetadataTable(job.ClientId)) { IsPrimary = true }]
                    : [],
            };
        }

        var columns = await context.MetadataColumns
            .Where(row => row.MetadataTableServerId == table.ServerId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var empty = MetadataSummary.EmptyRequiredCells(columns, table.SampleCount);
        return new DetailSection("Metadata Table", [
            new LinkItem(table.Name, new RecordLink.MetadataTable(table.ServerId)) { Detail = "Open the metadata table" },
            new FieldItem("Samples", Number(table.SampleCount)),
            new FieldItem("Columns", Number(columns.Count)),
            new FieldItem("Required Empty Cells", Number(empty), empty > 0 ? BadgeTone.Caution : BadgeTone.Good),
            new FieldItem("Staff-Only Columns", Number(columns.Count(column => column.StaffOnly))),
        ]);
    }

    private async Task<DetailSection> BookingsAsync(NotebookContext context, bool canBook, CancellationToken cancellationToken)
    {
        var rows = await context.InstrumentJobAnnotations
            .Where(row => row.InstrumentJobClientId == clientId && row.AnnotationType == NoteItems.Booking)
            .OrderBy(row => row.Order)
            .ThenBy(row => row.ServerId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var usages = await notes.BookingsAsync(context, rows.Select(row => row.InstrumentUsageServerId), cancellationToken).ConfigureAwait(false);
        return new DetailSection("Bookings", [
            .. rows.Select(row => row.InstrumentUsageServerId is { } id && usages.TryGetValue(id, out var usage)
                ? InstrumentPage.EntryFor(usage, usage.InstrumentName, Source)
                : new EntryItem("Booking", notes.BookingText(null))),
        ]) 
        {
            EmptyMessage = "No bookings.",
            Edits = canBook ? [new EditOption("Book Instrument", new RecordEdit.BookForJob(clientId)) { IsPrimary = true }] : [],
        };
    }

    private async Task<DetailSection> NotesAsync(
        NotebookContext context, bool showsCrossedOut, bool canAdd, CancellationToken cancellationToken)
    {
        var rows = await context.InstrumentJobNotes
            .Where(row => row.InstrumentJobClientId == clientId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return new DetailSection("Notes", [
            .. rows.Where(row => showsCrossedOut || !row.Scratched).OrderByDescending(row => ApiDate.Parse(row.CreatedAt)).Select(notes.From),
        ]) 
        {
            EmptyMessage = rows.Count == 0 ? "No notes yet." : "All notes are crossed out.",
            Edits = canAdd
                ?
                [
                    new EditOption("Add Note", new RecordEdit.AddJobNote(clientId, NoteInput.Text)) { IsPrimary = true },
                    new EditOption("Add Photo", new RecordEdit.AddJobNote(clientId, NoteInput.Photo)),
                    new EditOption("Add Video", new RecordEdit.AddJobNote(clientId, NoteInput.Video)),
                    new EditOption("Add Audio", new RecordEdit.AddJobNote(clientId, NoteInput.Audio)),
                    new EditOption("Add Sketch", new RecordEdit.AddJobNote(clientId, NoteInput.Sketch)),
                ]
                : [],
        };
    }
}

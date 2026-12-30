using System.Globalization;
using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Networking;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Browsing.Records;

internal sealed class JobPage(BrowseSource source, Guid clientId) : RecordPage(source)
{
    internal const string ShowsCrossedOut = "showsCrossedOut";
    private readonly NoteItems notes = new(source);

    public override Task RefreshAsync(DetailChoices choices, bool includesNotes, CancellationToken cancellationToken = default) =>
        Source.Sync?.Records.JobAsync(clientId, cancellationToken) ?? Task.CompletedTask;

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
                ]),
                new DetailSection("Assignment", [
                    new FieldItem("Lab Group", group?.Name ?? "None"),
                    new FieldItem("Staff", job.StaffUsernames.Count > 0 ? string.Join(", ", job.StaffUsernames) : "None"),
                ]),
                await MetadataAsync(context, job, cancellationToken).ConfigureAwait(false),
                await BookingsAsync(context, cancellationToken).ConfigureAwait(false),
                await NotesAsync(context, showsCrossedOut, cancellationToken).ConfigureAwait(false),
            ])
        {
            Badges = [new Badge(Labels.Status(job.Status)), .. Source.SyncState(job.ServerId)],
            Choices = [new DetailChoice(ShowsCrossedOut, "Show crossed-out notes", [], showsCrossedOut ? 1 : 0)],
        };
    }

    private static IEnumerable<FieldItem> Optional(string label, string value) => value.Length > 0 ? [new FieldItem(label, value)] : [];

    private static string TextOr(string? value, string fallback) => string.IsNullOrWhiteSpace(value) ? fallback : value;

    private static string Number(int value) => value.ToString(CultureInfo.CurrentCulture);

    private static async Task<DetailSection> MetadataAsync(NotebookContext context, CachedInstrumentJob job, CancellationToken cancellationToken)
    {
        var table = await context.MetadataTables.FirstOrDefaultAsync(row => row.ServerId == job.MetadataTableServerId, cancellationToken)
            .ConfigureAwait(false);
        if (table is null)
        {
            return new DetailSection("Metadata Table", [])
            {
                EmptyMessage = job.MetadataTableServerId is null ? "No metadata table." : "The metadata table isn't on this computer yet.",
            };
        }

        var columns = await context.MetadataColumns
            .Where(row => row.MetadataTableServerId == table.ServerId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var empty = MetadataSummary.EmptyRequiredCells(columns, table.SampleCount);
        return new DetailSection("Metadata Table", [
            new FieldItem("Name", table.Name),
            new FieldItem("Samples", Number(table.SampleCount)),
            new FieldItem("Columns", Number(columns.Count)),
            new FieldItem("Required Empty Cells", Number(empty), empty > 0 ? BadgeTone.Caution : BadgeTone.Good),
            new FieldItem("Staff-Only Columns", Number(columns.Count(column => column.StaffOnly))),
        ]);
    }

    private async Task<DetailSection> BookingsAsync(NotebookContext context, CancellationToken cancellationToken)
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
        ]) { EmptyMessage = "No bookings." };
    }

    private async Task<DetailSection> NotesAsync(NotebookContext context, bool showsCrossedOut, CancellationToken cancellationToken)
    {
        var rows = await context.InstrumentJobNotes
            .Where(row => row.InstrumentJobClientId == clientId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return new DetailSection("Notes", [
            .. rows.Where(row => showsCrossedOut || !row.Scratched).OrderByDescending(row => ApiDate.Parse(row.CreatedAt)).Select(notes.From),
        ]) { EmptyMessage = rows.Count == 0 ? "No notes yet." : "All notes are crossed out." };
    }
}

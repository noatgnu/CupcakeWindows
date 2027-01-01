using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Editing;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Browsing.Records;

internal sealed class MaintenancePage(BrowseSource source, long serverId) : NotebookPage(source)
{
    private const string Completed = "completed";
    private IReadOnlyList<MaintenanceLogAnnotationDto>? attachments;

    public static Badge BadgeFor(string status) => new(Labels.Status(status), status == Completed ? BadgeTone.Good : BadgeTone.Neutral);

    public override async Task RefreshAsync(DetailChoices choices, bool includesNotes, CancellationToken cancellationToken = default)
    {
        if (Source.Sync is { } sync)
        {
            attachments = await sync.Records.MaintenanceAttachmentsAsync(serverId, cancellationToken).ConfigureAwait(false);
        }
    }

    private protected override async Task<DetailPage?> ReadAsync(
        NotebookContext context, Viewer viewer, DetailChoices choices, CancellationToken cancellationToken)
    {
        if (await context.MaintenanceLogs.FirstOrDefaultAsync(row => row.ServerId == serverId, cancellationToken).ConfigureAwait(false)
            is not { } log)
        {
            return null;
        }

        var description = HtmlReader.Read(log.MaintenanceDescription);
        var notes = HtmlReader.Read(log.MaintenanceNotes);
        var canChange = Source.Sync is not null;
        return new DetailPage(
            $"{Labels.Status(log.MaintenanceType)} maintenance",
            [
                new DetailSection("Info", [
                    new LinkItem(log.InstrumentName, new RecordLink.Instrument(log.InstrumentServerId)) { Detail = "Instrument" },
                    new FieldItem("Date", Source.Moments.Absolute(log.MaintenanceDate)),
                ]),
                new DetailSection("Description", description.IsEmpty ? [] : [new TextItem(description)]) { EmptyMessage = "No description." },
                new DetailSection("Notes", notes.IsEmpty ? [] : [new TextItem(notes)]) { EmptyMessage = "No notes." },
                new DetailSection("Attachments", [.. (attachments ?? []).Select(EntryFor)])
                {
                    EmptyMessage = attachments is null
                        ? "Attached notes and files are shown when Cupcake can reach the server."
                        : "No attached notes or files.",
                    Edits = canChange
                        ?
                        [
                            new EditOption("Add Note", new RecordEdit.AddMaintenanceNote(serverId)) { IsPrimary = true },
                            new EditOption("Attach File", new RecordEdit.AttachToMaintenance(serverId)) { IsPrimary = true },
                        ]
                        : [],
                },
            ])
        {
            Badges = [BadgeFor(log.Status)],
            Edits = canChange && log.Status != Completed
                ? [new EditOption("Mark as Completed", new RecordEdit.CompleteMaintenance(serverId, log.InstrumentServerId)) { IsPrimary = true }]
                : [],
        };
    }

    private EntryItem EntryFor(MaintenanceLogAnnotationDto attachment)
    {
        var name = attachment.IsText ? "Note"
            : !string.IsNullOrEmpty(attachment.AnnotationName) ? attachment.AnnotationName : "Untitled file";
        return new EntryItem(name, Source.Moments.Absolute(attachment.CreatedAt))
        {
            Text = attachment.IsText ? HtmlReader.PlainText(attachment.AnnotationText) : "",
            Edits =
            [
                .. string.IsNullOrEmpty(attachment.FileUrl)
                    ? new EditOption[0]
                    : [new EditOption("Open", new RecordEdit.OpenFile(attachment.FileUrl)) { IsPrimary = true }],
                new EditOption("Delete", new RecordEdit.DeleteFile(attachment.Id, name, IsMaintenance: true)) { IsDestructive = true },
            ],
        };
    }
}

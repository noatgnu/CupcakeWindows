using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Editing;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Browsing;

internal sealed class NoteItems(BrowseSource source)
{
    public const string Booking = "booking";

    public IReadOnlySet<(NoteKind Kind, long ServerId)> Transcribing { get; set; } = new HashSet<(NoteKind, long)>();

    public static NoteMedia MediaOf(string annotationType) => annotationType switch
    {
        "image" => NoteMedia.Image,
        "audio" => NoteMedia.Audio,
        "video" => NoteMedia.Video,
        "sketch" => NoteMedia.Sketch,
        _ => NoteMedia.None,
    };

    public NoteItem From(CachedStepAnnotation row, IReadOnlyDictionary<long, CachedInstrumentUsage> bookings) =>
        Create(NoteKind.Step, row.ClientId, row, row.AnnotationText, row.CreatedAt, row.ServerId, row.Scratched) with
        {
            BelongsToStep = true,
            Text = row.AnnotationType == Booking
                ? HtmlReader.Read(BookingText(row.InstrumentUsageServerId is { } id ? bookings.GetValueOrDefault(id) : null))
                : BodyOf(row.AnnotationType, row.AnnotationText),
        };

    public NoteItem From(CachedSessionAnnotation row) =>
        Create(NoteKind.Session, row.ClientId, row, row.AnnotationText, row.CreatedAt, row.ServerId, row.Scratched);

    public NoteItem From(CachedInstrumentJobNote row)
    {
        var note = Create(NoteKind.Job, row.ClientId, row, row.AnnotationText, row.CreatedAt, row.ServerId, row.Scratched);
        return note with
        {
            Author = row.AuthorUsername ?? "",
            File = row.HasFile || row.PendingFileName is not null ? note.File : null,
            Badges = [new Badge(row.Role == "user" ? "Requester" : "Core staff"), .. note.Badges],
            Edits =
            [
                .. row.ServerId is not null && row.CanEdit && source.Sync is not null
                    ? new[] { CrossOut(NoteKind.Job, row.ClientId, row.Scratched) }
                    : [],
                .. row.ServerId is null || (row.CanDelete && source.Sync is not null) ? new[] { Delete(NoteKind.Job, row.ClientId) } : [],
            ],
        };
    }

    public static NoteItem From(CachedFolderAnnotation row) => new(LabelOf(row.AnnotationType, row.AnnotationText), "")
    {
        Text = BodyOf(row.AnnotationType, row.AnnotationText),
        Calculations = CalculationsIn(row.AnnotationType, row.AnnotationText),
        Transcript = Transcripts.PlainText(row.Transcription),
        Translation = Transcripts.PlainText(row.Translation),
        Language = row.Language ?? "",
    };

    public async Task<Dictionary<long, CachedInstrumentUsage>> BookingsAsync(
        NotebookContext context, IEnumerable<long?> usages, CancellationToken cancellationToken)
    {
        var ids = usages.Where(id => id is not null).Distinct().ToList();
        var rows = await context.InstrumentUsages.Where(row => ids.Contains(row.ServerId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.GroupBy(row => row.ServerId!.Value).ToDictionary(group => group.Key, group => group.First());
    }

    public string BookingText(CachedInstrumentUsage? usage) => usage is null
        ? "The booking's details aren't on this computer yet."
        : $"{usage.InstrumentName}\n{source.Moments.Range(usage.TimeStarted, usage.TimeEnded)}";

    private static EditOption CrossOut(NoteKind kind, Guid clientId, bool scratched) =>
        new(scratched ? "Restore" : "Cross Out", new RecordEdit.CrossOutNote(kind, clientId, !scratched));

    private static EditOption Delete(NoteKind kind, Guid clientId) =>
        new("Delete Note", new RecordEdit.DeleteNote(kind, clientId)) { IsDestructive = true };

    private static string LabelOf(string annotationType, string text) => annotationType switch
    {
        "image" => "Photo note",
        "audio" => "Audio note",
        "video" => "Video note",
        "sketch" => "Sketch note",
        Booking => "Booking",
        "calculator" => $"Calculator note ({Quantities.Count(CalculationsIn(annotationType, text).Count, "calculation")})",
        "mcalculator" => $"Molarity calculator note ({Quantities.Count(CalculationsIn(annotationType, text).Count, "calculation")})",
        _ => "Note",
    };

    private static RowList<Calculation> CalculationsIn(string annotationType, string text) =>
        annotationType is "calculator" or "mcalculator" ? CalculatorNotes.Read(annotationType, text) : [];

    private static RichText BodyOf(string annotationType, string text) =>
        annotationType is "calculator" or "mcalculator" or Booking ? RichText.Empty : HtmlReader.Read(text);

    private NoteItem Create(
        NoteKind kind, Guid clientId, IAnnotation row, string text, string createdAt, long? serverId, bool scratched) =>
        new(LabelOf(row.AnnotationType, text), source.Moments.Relative(createdAt))
        {
            Text = BodyOf(row.AnnotationType, text),
            Calculations = CalculationsIn(row.AnnotationType, text),
            Transcript = Transcripts.PlainText(row.Transcription),
            Translation = Transcripts.PlainText(row.Translation),
            Language = row.Language ?? "",
            File = MediaOf(row.AnnotationType) is not NoteMedia.None and var media ? new NoteFile(kind, clientId, media) : null,
            Badges =
            [
                .. source.SyncState(serverId),
                .. serverId is { } id && Transcribing.Contains((kind, id)) && string.IsNullOrWhiteSpace(row.Transcription)
                    ? [new Badge("Transcribing\u2026", BadgeTone.Caution)]
                    : Array.Empty<Badge>(),
            ],
            Scratched = scratched,
            Edits = [CrossOut(kind, clientId, scratched), Delete(kind, clientId)],
        };
}

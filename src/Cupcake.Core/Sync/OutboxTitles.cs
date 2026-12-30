using System.Globalization;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Sync;

public static class OutboxTitles
{
    private const string Unknown = "…";

    public static async Task<string> TitleAsync(this NotebookContext context, OutboxEntry entry, CancellationToken cancellationToken = default)
    {
        try
        {
            return await DescribeAsync(context, entry, cancellationToken).ConfigureAwait(false);
        }
        catch (SyncException)
        {
            var label = entry.OperationType.Label();
            return $"{char.ToUpperInvariant(label[0])}{label[1..]}";
        }
    }

    public static string StatusText(this OutboxEntry entry) => entry.Status switch
    {
        OutboxEntryStatus.Conflict => "Conflict with server",
        OutboxEntryStatus.Rejected => "Rejected by server",
        OutboxEntryStatus.Failed => "Failed",
        _ => "Waiting to sync",
    };

    private static async Task<string> DescribeAsync(NotebookContext context, OutboxEntry entry, CancellationToken cancellationToken)
    {
        switch (entry.OperationType)
        {
            case OutboxOperationType.CreateProtocol:
                return $"Create protocol: {await FindAsync<CachedProtocol>(row => row.ProtocolTitle, Unknown).ConfigureAwait(false)}";
            case OutboxOperationType.CreateSection:
                return $"Create section: {await FindAsync<CachedProtocolSection>(row => row.SectionDescription, "Untitled Section").ConfigureAwait(false)}";
            case OutboxOperationType.CreateStep:
                return $"Create step: {await FindAsync<CachedProtocolStep>(row => row.StepDescription, Unknown).ConfigureAwait(false)}";
            case OutboxOperationType.CreateSession:
                return $"Create session: {await FindAsync<CachedSession>(row => row.Name, "Untitled Session").ConfigureAwait(false)}";
            case OutboxOperationType.CreateStepReagent:
                var name = await context.StepReagents
                    .Where(row => row.ClientId == entry.RelatedClientId)
                    .Join(context.Reagents, row => row.ReagentClientId, reagent => reagent.ClientId, (_, reagent) => reagent.Name)
                    .FirstOrDefaultAsync(cancellationToken)
                    .ConfigureAwait(false);
                return name is null ? "Attach reagent" : $"Attach reagent: {name}";
            case OutboxOperationType.CreateTextAnnotation:
                return $"Add note: {await FindAsync<CachedStepAnnotation>(row => row.AnnotationText, Unknown).ConfigureAwait(false)}";
            case OutboxOperationType.CreateStoredReagent:
                return $"Add stock: {await FindAsync<CachedStoredReagent>(row => row.ReagentName, "Reagent").ConfigureAwait(false)}";
            case OutboxOperationType.UpdateStoredReagent:
                return $"Update reagent: {await FindAsync<CachedStoredReagent>(row => row.ReagentName, "Reagent").ConfigureAwait(false)}";
            case OutboxOperationType.CreateReagentAction:
                return "Record " + await FindAsync<CachedReagentAction>(
                    row => $"{row.ActionType}: {row.Quantity.ToString(CultureInfo.CurrentCulture)}", $"action: {Unknown}").ConfigureAwait(false);
            case OutboxOperationType.CreateInstrumentUsage:
                return $"Book instrument: {await FindAsync<CachedInstrumentUsage>(row => row.InstrumentName, Unknown).ConfigureAwait(false)}";
            case OutboxOperationType.CreateProject:
                return $"Create project: {await FindAsync<CachedProject>(row => row.ProjectName, "Project").ConfigureAwait(false)}";
            case OutboxOperationType.CreateInstrumentJob:
                return $"Create job: {await FindAsync<CachedInstrumentJob>(row => row.JobName, "Untitled Job").ConfigureAwait(false)}";
            case OutboxOperationType.CreateStepAudioAnnotation:
                return $"Add audio note: {await FindAsync<CachedStepAnnotation>(SpokenText, Unknown).ConfigureAwait(false)}";
            case OutboxOperationType.CreateSessionAudioAnnotation:
                return $"Add session audio note: {await FindAsync<CachedSessionAnnotation>(SpokenText, Unknown).ConfigureAwait(false)}";
            case OutboxOperationType.CreateSessionTextAnnotation:
                return $"Add session note: {await FindAsync<CachedSessionAnnotation>(row => row.AnnotationText, Unknown).ConfigureAwait(false)}";
            case OutboxOperationType.CreateInstrumentJobTextNote:
                return $"Add job note: {await FindAsync<CachedInstrumentJobNote>(row => row.AnnotationText, Unknown).ConfigureAwait(false)}";
            case OutboxOperationType.CreateInstrumentJobFileNote:
                return $"Add job {await FindAsync<CachedInstrumentJobNote>(row => FileKind(row.AnnotationType), "file").ConfigureAwait(false)}";
            case OutboxOperationType.SyncTimeKeeperAction:
                return $"Timer {OutboxPayload.Read<TimeKeeperActionPayload>(entry).Action.ToString().ToLowerInvariant()}";
            case OutboxOperationType.BulkUpdateMetadataColumnValues:
                var count = OutboxPayload.Read<BulkUpdateMetadataColumnValuesPayload>(entry).Updates.Count;
                return $"Update metadata values ({count} sample{(count == 1 ? "" : "s")})";
            case OutboxOperationType.AddMetadataColumn:
                return $"Add metadata column: {OutboxPayload.Read<AddMetadataColumnPayload>(entry).Name}";
            case OutboxOperationType.SetSessionAnnotationMetadataValue:
                var value = OutboxPayload.Read<SetSessionAnnotationMetadataValuePayload>(entry);
                return $"Set {value.ColumnName} to {value.Value}";
            case OutboxOperationType.AttachLocalSdrfToJob:
                var attach = OutboxPayload.Read<AttachLocalSdrfToJobPayload>(entry);
                return $"Attach SDRF: {attach.FileName} → {attach.JobName}";
            default:
                return FixedTitle(entry.OperationType);
        }

        async Task<string> FindAsync<TRow>(Func<TRow, string?> text, string missing)
            where TRow : class, IServerLinked
        {
            var row = await context.Set<TRow>()
                .AsNoTracking()
                .FirstOrDefaultAsync(candidate => candidate.ClientId == entry.RelatedClientId, cancellationToken)
                .ConfigureAwait(false);
            return row is not null && text(row) is { Length: > 0 } found ? found : missing;
        }
    }

    private static string FixedTitle(OutboxOperationType operation) => operation switch
    {
        OutboxOperationType.DeleteStoredReagent => "Delete stored reagent",
        OutboxOperationType.CreateStepImageAnnotation => "Add photo note",
        OutboxOperationType.CreateSessionImageAnnotation => "Add session photo note",
        OutboxOperationType.CreateStepVideoAnnotation => "Add video note",
        OutboxOperationType.CreateSessionVideoAnnotation => "Add session video note",
        OutboxOperationType.CreateStepSketchAnnotation => "Add sketch note",
        OutboxOperationType.CreateSessionSketchAnnotation => "Add session sketch note",
        OutboxOperationType.CreateFavouriteMetadataOption => "Save favourite metadata value",
        OutboxOperationType.DeleteFavouriteMetadataOption => "Delete favourite metadata value",
        OutboxOperationType.UpdateMetadataColumnValue => "Update metadata value",
        OutboxOperationType.UpdateStorageObjectAccess => "Update storage access",
        OutboxOperationType.CreateTranscriptionTerm => "Add dictation term",
        OutboxOperationType.UpdateTranscriptionTerm => "Update dictation term",
        OutboxOperationType.DeleteTranscriptionTerm => "Remove dictation term",
        OutboxOperationType.UpdateStepAnnotationTranscription
            or OutboxOperationType.UpdateSessionAnnotationTranscription
            or OutboxOperationType.UpdateInstrumentJobNoteTranscription => "Save transcript",
        OutboxOperationType.RequestStepAnnotationTranscription
            or OutboxOperationType.RequestSessionAnnotationTranscription
            or OutboxOperationType.RequestInstrumentJobNoteTranscription => "Request server transcription",
        _ => throw new ArgumentOutOfRangeException(nameof(operation), operation, null),
    };

    private static string FileKind(string annotationType) => annotationType switch
    {
        "audio" => "recording",
        "image" => "photo",
        "video" => "video",
        _ => "file",
    };

    private static string? SpokenText(IAnnotation note) => note.Transcription is null
        ? null
        : string.Join(' ', note.Transcription
            .Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Where(line => line != "WEBVTT" && !line.Contains("-->", StringComparison.Ordinal)));
}

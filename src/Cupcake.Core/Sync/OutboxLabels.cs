using Cupcake.Core.Notebooks.Entities;

namespace Cupcake.Core.Sync;

public static class OutboxLabels
{
    public static string Label(this OutboxOperationType operation) => operation switch
    {
        OutboxOperationType.CreateProtocol => "protocol",
        OutboxOperationType.CreateSection => "section",
        OutboxOperationType.CreateStep => "step",
        OutboxOperationType.CreateSession => "session",
        OutboxOperationType.CreateStepReagent => "step reagent",
        OutboxOperationType.CreateTextAnnotation => "note",
        OutboxOperationType.CreateStoredReagent => "stored reagent",
        OutboxOperationType.UpdateStoredReagent => "reagent edit",
        OutboxOperationType.DeleteStoredReagent => "reagent removal",
        OutboxOperationType.CreateReagentAction => "reagent action",
        OutboxOperationType.CreateInstrumentUsage => "instrument booking",
        OutboxOperationType.CreateProject => "project",
        OutboxOperationType.CreateInstrumentJob => "job",
        OutboxOperationType.CreateStepAudioAnnotation or OutboxOperationType.CreateSessionAudioAnnotation => "audio note",
        OutboxOperationType.CreateStepImageAnnotation or OutboxOperationType.CreateSessionImageAnnotation => "photo note",
        OutboxOperationType.CreateStepVideoAnnotation or OutboxOperationType.CreateSessionVideoAnnotation => "video note",
        OutboxOperationType.CreateStepSketchAnnotation or OutboxOperationType.CreateSessionSketchAnnotation => "sketch note",
        OutboxOperationType.SyncTimeKeeperAction => "timer",
        OutboxOperationType.CreateFavouriteMetadataOption => "favourite",
        OutboxOperationType.DeleteFavouriteMetadataOption => "favourite removal",
        OutboxOperationType.UpdateMetadataColumnValue => "metadata edit",
        OutboxOperationType.BulkUpdateMetadataColumnValues => "metadata bulk edit",
        OutboxOperationType.AddMetadataColumn => "metadata column",
        OutboxOperationType.UpdateStorageObjectAccess => "storage access",
        OutboxOperationType.CreateSessionTextAnnotation => "session note",
        OutboxOperationType.SetSessionAnnotationMetadataValue => "bench value",
        OutboxOperationType.CreateTranscriptionTerm => "dictation term",
        OutboxOperationType.UpdateTranscriptionTerm => "dictation term edit",
        OutboxOperationType.DeleteTranscriptionTerm => "dictation term removal",
        OutboxOperationType.UpdateStepAnnotationTranscription
            or OutboxOperationType.UpdateSessionAnnotationTranscription
            or OutboxOperationType.UpdateInstrumentJobNoteTranscription => "transcript",
        OutboxOperationType.RequestStepAnnotationTranscription
            or OutboxOperationType.RequestSessionAnnotationTranscription
            or OutboxOperationType.RequestInstrumentJobNoteTranscription => "server transcription request",
        OutboxOperationType.CreateInstrumentJobTextNote => "job note",
        OutboxOperationType.CreateInstrumentJobFileNote => "job attachment",
        OutboxOperationType.AttachLocalSdrfToJob => "SDRF file",
        _ => throw new ArgumentOutOfRangeException(nameof(operation), operation, null),
    };
}

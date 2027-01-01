using System.Globalization;
using System.Text.Json;

namespace Cupcake.Core.Sync;

public enum LiveTopic
{
    Notifications,
    Timers,
}

public enum TranscriptState
{
    Started,
    Completed,
    Failed,
}

public abstract record LiveEvent
{
    public sealed record Connected : LiveEvent;

    public sealed record TaskChanged(string TaskId, string Status) : LiveEvent
    {
        public string? TaskType { get; init; }

        public double? Progress { get; init; }

        public string? Description { get; init; }

        public string? Error { get; init; }
    }

    public sealed record TableChanged(long TableServerId) : LiveEvent;

    public sealed record TranscriptChanged(long AnnotationServerId, TranscriptState State) : LiveEvent;

    public sealed record TimerChanged(long? SessionServerId) : LiveEvent;

    internal static LiveEvent? Read(LiveTopic topic, string message)
    {
        try
        {
            using var document = JsonDocument.Parse(message);
            return document.RootElement.ValueKind == JsonValueKind.Object ? Read(topic, document.RootElement) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static LiveEvent? Read(LiveTopic topic, JsonElement message) => (topic, Text(message, "type")) switch
    {
        (LiveTopic.Notifications, "subscription.confirmed") => new Connected(),
        (LiveTopic.Notifications, "async_task.update") when Text(message, "task_id") is { } id && Text(message, "status") is { } status =>
            new TaskChanged(id, status)
            {
                TaskType = Text(message, "task_type"),
                Progress = message.TryGetProperty("progress_percentage", out var progress) && progress.ValueKind == JsonValueKind.Number
                    ? progress.GetDouble()
                    : null,
                Description = Text(message, "progress_description"),
                Error = Text(message, "error_message"),
            },
        (LiveTopic.Notifications, "transcription.started") => Transcript(message, TranscriptState.Started),
        (LiveTopic.Notifications, "transcription.completed") => Transcript(message, TranscriptState.Completed),
        (LiveTopic.Notifications, "transcription.failed") => Transcript(message, TranscriptState.Failed),
        (LiveTopic.Timers, "ccrv.connection.established") => new Connected(),
        (LiveTopic.Timers, "timekeeper.started" or "timekeeper.stopped" or "timekeeper.updated") => new TimerChanged(Number(message, "sessionId")),
        _ => null,
    };

    private static TranscriptChanged? Transcript(JsonElement message, TranscriptState state) =>
        Number(message, "annotation_id") is { } id ? new TranscriptChanged(id, state) : null;

    private static string? Text(JsonElement message, string name) =>
        message.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static long? Number(JsonElement message, string name) =>
        !message.TryGetProperty(name, out var value) ? null
        : value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number) ? number
        : value.ValueKind == JsonValueKind.String
            && long.TryParse(value.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out var written) ? written
        : null;
}

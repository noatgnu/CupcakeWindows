using System.Text.Json.Serialization;
using Cupcake.Core.Networking.Json;

namespace Cupcake.Core.Networking.Dtos;

public sealed record AsyncTaskDto
{
    public required string Id { get; init; }

    public required string TaskType { get; init; }

    public string? TaskTypeDisplay { get; init; }

    public required string Status { get; init; }

    public long? MetadataTableId { get; init; }

    public long? MetadataTable { get; init; }

    public string? MetadataTableName { get; init; }

    [DefaultIfNull]
    public double ProgressPercentage { get; init; } = 0;

    [DefaultIfNull]
    public string ProgressDescription { get; init; } = "";

    public string? CreatedAt { get; init; }

    public string? StartedAt { get; init; }

    public string? CompletedAt { get; init; }

    public double? Duration { get; init; }

    [DefaultIfNull]
    public string ErrorMessage { get; init; } = "";

    public string? Traceback { get; init; }

    [JsonIgnore]
    public long? TableId => MetadataTableId ?? MetadataTable;

    [JsonIgnore]
    public bool IsTerminal => Status is "SUCCESS" or "FAILURE" or "CANCELLED";
}

public sealed record AsyncExportRequest
{
    public required long MetadataTableId { get; init; }

    public required IReadOnlyList<long> MetadataColumnIds { get; init; }

    public required int SampleNumber { get; init; }

    public required bool IncludePools { get; init; }

    public required bool IncludeAnnotationTool { get; init; }

    public string? AnnotationTool { get; init; }
}

public sealed record AsyncTaskCreatedResponse
{
    public required string TaskId { get; init; }

    public required string Message { get; init; }
}

public sealed record AsyncTaskDownloadUrlResponse
{
    public required string DownloadUrl { get; init; }

    public required string Filename { get; init; }

    public string? ContentType { get; init; }

    public int? FileSize { get; init; }
}

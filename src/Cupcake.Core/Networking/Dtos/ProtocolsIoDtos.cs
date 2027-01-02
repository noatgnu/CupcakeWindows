using System.Globalization;
using System.Text.Json.Serialization;

namespace Cupcake.Core.Networking.Dtos;

public sealed record ProtocolsIoAccountStatusDto
{
    public required bool Connected { get; init; }

    public string? Username { get; init; }

    public string? Name { get; init; }

    public string? ConnectedAt { get; init; }

    public string? LastUsedAt { get; init; }
}

public sealed class ProtocolsIoConnectRequest
{
    public required string AccessToken { get; init; }
}

public sealed record ProtocolsIoPage<TItem>
{
    public required IReadOnlyList<TItem> Items { get; init; }

    public required int Page { get; init; }

    public required int TotalPages { get; init; }

    public required int TotalResults { get; init; }

    public required bool HasNext { get; init; }
}

public sealed record ProtocolsIoWorkspaceDto
{
    public required string Uri { get; init; }

    public required string Title { get; init; }

    public required string Description { get; init; }
}

public sealed record ProtocolsIoWorkspaceRefDto
{
    public int? Id { get; init; }

    public required string Title { get; init; }
}

public sealed record ProtocolsIoBrowseItemDto
{
    public required string Kind { get; init; }

    public required string Title { get; init; }

    public string? Guid { get; init; }

    public string? ParentGuid { get; init; }

    public bool? HasSubfolders { get; init; }

    [JsonPropertyName("id")]
    public long? ProtocolId { get; init; }

    public string? Uri { get; init; }

    public string? ProtocolType { get; init; }

    public bool? Importable { get; init; }

    public ProtocolsIoWorkspaceRefDto? Workspace { get; init; }

    [JsonIgnore]
    public bool IsFolder => Kind == "folder";

    [JsonIgnore]
    public string RowKey => IsFolder ? $"folder:{Guid ?? Title}" : $"protocol:{Uri ?? (ProtocolId ?? 0).ToString(CultureInfo.InvariantCulture)}";
}

public sealed record ImportProtocolFromAccountRequest
{
    [JsonPropertyName("protocol")]
    public required string ProtocolReference { get; init; }
}

public sealed record ProtocolsIoExportDto
{
    public required int Id { get; init; }

    [JsonPropertyName("protocol")]
    public required long ProtocolId { get; init; }

    public long? Session { get; init; }

    public required string VariationHash { get; init; }

    public long? ExportedBy { get; init; }

    public string? ExportedByUsername { get; init; }

    public required int ProtocolsIoId { get; init; }

    public required string ProtocolsIoGuid { get; init; }

    public required string ProtocolsIoUri { get; init; }

    public required string ProtocolsIoUrl { get; init; }

    public required IReadOnlyList<int> StepIds { get; init; }

    public required string ExportedAt { get; init; }
}

public sealed record ProtocolsIoRunDto
{
    public required int Id { get; init; }

    public required long Session { get; init; }

    [JsonPropertyName("protocol")]
    public required long ProtocolId { get; init; }

    public required string ProtocolTitle { get; init; }

    public long? ProtocolExport { get; init; }

    public long? ExportedBy { get; init; }

    public string? ExportedByUsername { get; init; }

    public required int RecordId { get; init; }

    public required string RecordGuid { get; init; }

    public required string RecordUrl { get; init; }

    public required int ItemId { get; init; }

    public required string Title { get; init; }

    public required int CommentCount { get; init; }

    public required string CreatedAt { get; init; }

    public required string ExportedAt { get; init; }
}

public sealed record ProtocolsIoSessionExportStatusEntryDto
{
    [JsonPropertyName("protocol")]
    public required long ProtocolId { get; init; }

    public required string ProtocolTitle { get; init; }

    public ProtocolsIoExportDto? ProtocolExport { get; init; }

    public required int VariedSteps { get; init; }

    public ProtocolsIoRunDto? Run { get; init; }

    public required bool RunIsCurrent { get; init; }
}

public sealed record ProtocolsIoExportQueuedResponse
{
    public required string TaskId { get; init; }

    public required string Message { get; init; }
}

public sealed record ProtocolsIoExportProtocolRequest
{
    public required string Target { get; init; }

    public double ScalingFactor { get; init; } = 1.0;
}

public sealed record ProtocolsIoExportSessionRequest
{
    public IReadOnlyList<long>? Protocols { get; init; }

    public bool NewRuns { get; init; }

    public string? Folder { get; init; }

    public string? SessionUrl { get; init; }
}

public sealed record ProtocolsIoExportTaskDto
{
    public required string Status { get; init; }

    public ProtocolsIoExportResultDto? Result { get; init; }
}

public sealed record ProtocolsIoExportResultDto
{
    public string? ProtocolUrl { get; init; }

    public int StepsSaved { get; init; }

    public IReadOnlyList<string> StepsDeleted { get; init; } = [];

    public IReadOnlyList<string> Warnings { get; init; } = [];

    public IReadOnlyList<ProtocolsIoRunResultDto> Runs { get; init; } = [];
}

public sealed record ProtocolsIoRunResultDto
{
    public required string RecordUrl { get; init; }

    public required string Title { get; init; }

    public int CommentsAdded { get; init; }

    public int CommentsUpdated { get; init; }

    public int CommentsDeleted { get; init; }

    public IReadOnlyList<string> Warnings { get; init; } = [];
}

using System.Text.Json.Serialization;
using Cupcake.Core.Networking.Json;

namespace Cupcake.Core.Networking.Dtos;

public sealed record InstrumentJobDto
{
    public required long Id { get; init; }

    public string? JobName { get; init; }

    public required string JobType { get; init; }

    public required string Status { get; init; }

    public long? Project { get; init; }

    public long? Instrument { get; init; }

    public string? SubmittedAt { get; init; }

    public string? CompletedAt { get; init; }

    public long? MetadataTable { get; init; }

    public long? LabGroup { get; init; }

    [DefaultIfNull]
    public IReadOnlyList<long> Staff { get; init; } = [];

    [DefaultIfNull]
    public IReadOnlyList<string> StaffUsernames { get; init; } = [];

    [DefaultIfNull]
    public bool CanEditStaffOnlyColumns { get; init; } = false;

    public string? Funder { get; init; }

    public string? CostCenter { get; init; }

    public string? CreatedAt { get; init; }

    public string? UpdatedAt { get; init; }

    public long? User { get; init; }

    public string? UserUsername { get; init; }
}

public sealed record UpdateInstrumentJobFunderCostCenterRequest
{
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? Funder { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? CostCenter { get; init; }
}

public sealed record UpdateInstrumentJobProjectRequest
{
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public long? Project { get; init; }
}

public sealed record UpdateInstrumentJobLabGroupRequest
{
    public required long LabGroup { get; init; }
}

public sealed record UpdateInstrumentJobInstrumentRequest
{
    public required long Instrument { get; init; }
}

public sealed record UpdateInstrumentJobStaffRequest
{
    public required IReadOnlyList<long> Staff { get; init; }
}

public sealed record CreateInstrumentJobRequest
{
    public string JobType { get; init; } = "analysis";

    public string? JobName { get; init; }

    public long? Project { get; init; }
}

public sealed record ProjectColumnValuesResponse
{
    public required IReadOnlyList<string> Values { get; init; }

    public IReadOnlyList<string>? SessionAnnotationValues { get; init; }
}

public sealed record InstrumentJobDetailsDto
{
    public required long Id { get; init; }

    public string? JobName { get; init; }

    public int? SampleNumber { get; init; }

    public string? SearchEngine { get; init; }

    public string? SearchEngineVersion { get; init; }

    public string? Method { get; init; }

    public string? Location { get; init; }

    [DefaultIfNull]
    public bool CanEdit { get; init; } = false;
}

public sealed record UpdateInstrumentJobDetailsRequest
{
    public required string JobName { get; init; }

    public required int SampleNumber { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? SearchEngine { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? SearchEngineVersion { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? Method { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? Location { get; init; }
}

public sealed record AttachMetadataTableRequest
{
    public required long MetadataTable { get; init; }
}

public sealed record InstrumentJobActionResponse
{
    public string? Message { get; init; }

    public required InstrumentJobDto Job { get; init; }
}

public sealed record EmptyRequest;

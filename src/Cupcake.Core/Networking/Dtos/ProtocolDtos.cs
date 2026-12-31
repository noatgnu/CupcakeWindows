using System.Text.Json.Serialization;
using Cupcake.Core.Networking.Json;

namespace Cupcake.Core.Networking.Dtos;

public sealed record ProtocolStepDto
{
    public required long Id { get; init; }

    public required string StepDescription { get; init; }

    public required int Order { get; init; }

    public int? StepDuration { get; init; }
}

public sealed record ProtocolSectionDto
{
    public required long Id { get; init; }

    public string? SectionDescription { get; init; }

    public required int Order { get; init; }

    public int? SectionDuration { get; init; }

    public required IReadOnlyList<ProtocolStepDto> Steps { get; init; }
}

public sealed record SavedProtocolSectionDto
{
    public required long Id { get; init; }
}

public sealed record ProtocolDto
{
    public required long Id { get; init; }

    public required string ProtocolTitle { get; init; }

    public string? ProtocolDescription { get; init; }

    public required bool Enabled { get; init; }

    [DefaultIfNull]
    public IReadOnlyList<ProtocolSectionDto> Sections { get; init; } = [];

    public string? CreatedAt { get; init; }

    public string? UpdatedAt { get; init; }

    public long? Owner { get; init; }

    public string? OwnerUsername { get; init; }

    [DefaultIfNull]
    public IReadOnlyList<long> Editors { get; init; } = [];

    [DefaultIfNull]
    public IReadOnlyList<string> EditorsUsernames { get; init; } = [];

    [DefaultIfNull]
    public IReadOnlyList<long> Viewers { get; init; } = [];

    [DefaultIfNull]
    public IReadOnlyList<string> ViewersUsernames { get; init; } = [];
}

public sealed record UpdateProtocolAccessRequest
{
    public required IReadOnlyList<long> Editors { get; init; }

    public required IReadOnlyList<long> Viewers { get; init; }
}

public sealed record CreateProtocolRequest
{
    public required string ProtocolTitle { get; init; }

    public string? ProtocolDescription { get; init; }

    public required bool Enabled { get; init; }
}

public sealed record UpdateProtocolRequest
{
    public required string ProtocolTitle { get; init; }

    public string? ProtocolDescription { get; init; }

    public required bool Enabled { get; init; }
}

public sealed record CreateProtocolSectionRequest
{
    public required long Protocol { get; init; }

    public string? SectionDescription { get; init; }

    public int? SectionDuration { get; init; }

    public required int Order { get; init; }
}

public sealed record UpdateProtocolSectionRequest
{
    public string? SectionDescription { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public int? SectionDuration { get; init; }
}

public sealed record CreateProtocolStepRequest
{
    public required long Protocol { get; init; }

    public required long StepSection { get; init; }

    public required string StepDescription { get; init; }

    public int? StepDuration { get; init; }

    public required int Order { get; init; }
}

public sealed record UpdateProtocolStepRequest
{
    public required string StepDescription { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public int? StepDuration { get; init; }
}

public sealed record ImportProtocolFromUrlRequest
{
    public required string Url { get; init; }
}

public sealed record ExportUrlResponse
{
    public required string DownloadUrl { get; init; }
}

namespace Cupcake.Core.Networking.Dtos;

public sealed record VocabularyDto
{
    public required int Id { get; init; }

    public required string Key { get; init; }

    public required string Label { get; init; }

    public required string Kind { get; init; }

    public required string Description { get; init; }

    public required string Provider { get; init; }

    public required string Storage { get; init; }

    public required string Status { get; init; }

    public required bool Approved { get; init; }

    public long? LabGroup { get; init; }

    public string? LabGroupName { get; init; }

    public long? Owner { get; init; }

    public string? OwnerUsername { get; init; }

    public long? Plugin { get; init; }

    public string? PluginName { get; init; }

    public required string SdrfShortName { get; init; }

    public required bool LiveSearch { get; init; }

    public required bool CanManage { get; init; }

    public required int TermCount { get; init; }

    public string? LastLoadedAt { get; init; }

    public string? LastError { get; init; }

    public required string CreatedAt { get; init; }

    public required string UpdatedAt { get; init; }
}

public sealed record VocabularyTermDto
{
    public required int Id { get; init; }

    public required string Vocabulary { get; init; }

    public required string ExternalId { get; init; }

    public required string Name { get; init; }

    public required string Description { get; init; }

    public required IReadOnlyList<string> Synonyms { get; init; }

    public required bool Obsolete { get; init; }

    public string? FetchedAt { get; init; }
}

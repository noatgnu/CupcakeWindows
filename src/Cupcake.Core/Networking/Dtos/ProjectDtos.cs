namespace Cupcake.Core.Networking.Dtos;

public sealed record ProjectDto
{
    public required long Id { get; init; }

    public required string ProjectName { get; init; }

    public string? ProjectDescription { get; init; }

    public string? CreatedAt { get; init; }

    public string? UpdatedAt { get; init; }
}

public sealed record CreateProjectRequest
{
    public required string ProjectName { get; init; }

    public string? ProjectDescription { get; init; }
}

public sealed record UpdateProjectRequest
{
    public required string ProjectName { get; init; }

    public string? ProjectDescription { get; init; }
}

namespace Cupcake.Core.Notebooks.Entities;

public sealed class CachedLabGroup : IServerKeyed
{
    public required long ServerId { get; set; }

    public required string Name { get; set; }

    public string? GroupDescription { get; set; }

    public long? ParentGroupServerId { get; set; }

    public List<string> FullPathNames { get; set; } = [];

    public long? CreatorServerId { get; set; }

    public string? CreatorName { get; set; }

    public bool IsActive { get; set; } = true;

    public bool AllowMemberInvites { get; set; } = true;

    public bool AllowProcessJobs { get; set; }

    public int MemberCount { get; set; }

    public int SubGroupsCount { get; set; }

    public bool IsCreator { get; set; }

    public bool IsMember { get; set; }

    public bool CanInvite { get; set; }

    public bool CanManage { get; set; }

    public bool CanProcessJobs { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

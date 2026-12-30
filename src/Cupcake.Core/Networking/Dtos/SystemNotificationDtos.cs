using System.Text.Json.Serialization;
using Cupcake.Core.Networking.Json;

namespace Cupcake.Core.Networking.Dtos;

public sealed record SystemNotificationDto
{
    public required string Id { get; init; }

    [DefaultIfNull]
    public string Title { get; init; } = "";

    [DefaultIfNull]
    public string Message { get; init; } = "";

    [DefaultIfNull("system")]
    public string NotificationType { get; init; } = "system";

    [DefaultIfNull("normal")]
    public string Priority { get; init; } = "normal";

    public long? Sender { get; init; }

    [DefaultIfNull]
    public bool IsRead { get; init; } = false;

    public string? CreatedAt { get; init; }

    public string? RelatedObjectType { get; init; }

    public long? ObjectId { get; init; }

    [JsonIgnore]
    public SystemNotificationTarget? Target => (RelatedObjectType, ObjectId) switch
    {
        ("instrument", { } id) => new SystemNotificationTarget.Instrument(id),
        ("storedreagent", { } id) => new SystemNotificationTarget.StoredReagent(id),
        _ => null,
    };

    [JsonIgnore]
    public DateTimeOffset? CreatedDate => ApiDate.Parse(CreatedAt);

    public SystemNotificationDto MarkedRead() => this with { IsRead = true };
}

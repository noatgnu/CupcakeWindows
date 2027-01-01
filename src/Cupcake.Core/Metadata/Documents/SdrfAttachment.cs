using System.Text.Json.Serialization;

namespace Cupcake.Core.Metadata.Documents;

[JsonDerivedType(typeof(Waiting), "waiting")]
[JsonDerivedType(typeof(Attached), "attached")]
public abstract record SdrfAttachment(Guid JobClientId, string JobName)
{
    public sealed record Waiting(Guid JobClientId, string JobName, Guid EntryId) : SdrfAttachment(JobClientId, JobName);

    public sealed record Attached(Guid JobClientId, string JobName, long JobServerId, long TableServerId) : SdrfAttachment(JobClientId, JobName);
}

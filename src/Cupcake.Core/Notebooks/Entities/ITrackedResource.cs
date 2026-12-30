namespace Cupcake.Core.Notebooks.Entities;

public interface ITrackedResource
{
    long? TrackedServerId { get; }

    DateTimeOffset? MissingSince { get; set; }
}

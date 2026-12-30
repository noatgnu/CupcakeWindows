namespace Cupcake.Core.Notebooks.Entities;

public enum OutboxEntryStatus
{
    Pending,
    Failed,
    Rejected,
    Conflict,
}

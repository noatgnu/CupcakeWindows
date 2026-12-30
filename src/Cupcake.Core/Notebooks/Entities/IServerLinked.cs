namespace Cupcake.Core.Notebooks.Entities;

public interface IServerLinked
{
    Guid ClientId { get; }

    long? ServerId { get; set; }
}

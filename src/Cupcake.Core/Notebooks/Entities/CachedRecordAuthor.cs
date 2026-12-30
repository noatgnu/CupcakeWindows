namespace Cupcake.Core.Notebooks.Entities;

public sealed class CachedRecordAuthor
{
    public required RecordAuthorKind Kind { get; set; }

    public required long RecordServerId { get; set; }

    public long? AuthorServerId { get; set; }

    public string? AuthorUsername { get; set; }
}

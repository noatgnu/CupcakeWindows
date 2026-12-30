namespace Cupcake.Core.Browsing;

public sealed record BrowseRow(string Id, string Title, RecordLink? Link)
{
    public RowList<string> Details { get; init; } = [];

    public RowList<Badge> Badges { get; init; } = [];

    public bool IsUnread { get; init; }

    public override string ToString() => IsUnread ? $"{Title}, unread" : Title;
}

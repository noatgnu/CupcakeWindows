namespace Cupcake.Core.Browsing;

public sealed record BrowseFilter(string Name, RowList<string> Options);

public sealed record Crumb(string Title, long? Location);

public sealed record BrowseResult(RowList<BrowseRow> Rows, string EmptyTitle, string EmptyMessage = "")
{
    public RowList<Crumb> Crumbs { get; init; } = [];

    public string ToggleLabel { get; init; } = "";

    public string Notice { get; init; } = "";
}

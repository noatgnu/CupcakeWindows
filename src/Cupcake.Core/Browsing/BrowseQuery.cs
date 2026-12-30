namespace Cupcake.Core.Browsing;

public sealed record BrowseQuery
{
    public string Search { get; init; } = "";

    public RowList<int> Filters { get; init; } = [];

    public bool IsToggled { get; init; }

    public long? Location { get; init; }

    public bool Refetches { get; init; }

    internal int Filter(int index) => index < Filters.Count ? Filters[index] : 0;

    internal bool Matches(params ReadOnlySpan<string?> values)
    {
        var search = Search.Trim();
        if (search.Length == 0)
        {
            return true;
        }

        foreach (var value in values)
        {
            if (value?.Contains(search, StringComparison.CurrentCultureIgnoreCase) == true)
            {
                return true;
            }
        }

        return false;
    }
}

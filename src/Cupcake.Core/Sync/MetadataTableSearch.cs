using System.Globalization;

namespace Cupcake.Core.Sync;

internal sealed record MetadataTableSearch
{
    public string Text { get; init; } = "";

    public long? LabGroup { get; init; }

    public bool IncludesShared { get; init; }

    public bool IncludesEverything { get; init; }

    public string ColumnName { get; init; } = "";

    public string ColumnValue { get; init; } = "";

    public string ColumnType { get; init; } = "";

    public bool IsExact { get; init; }

    public int Offset { get; init; }

    public IEnumerable<KeyValuePair<string, string>> Query()
    {
        if (Text.Length > 0)
        {
            yield return new("search", Text);
        }

        if (LabGroup is { } group)
        {
            yield return SyncConnection.Filter("lab_group_id", group);
        }

        if (IncludesShared)
        {
            yield return new("show_shared", "true");
        }

        if (IncludesEverything)
        {
            yield return new("admin_view", "true");
        }

        (string Name, string Value)[] column = [("column_name", ColumnName), ("column_value", ColumnValue), ("column_type", ColumnType)];
        foreach (var (name, value) in column.Where(filter => filter.Value.Length > 0))
        {
            yield return new(name, value);
        }

        if (column.Any(filter => filter.Value.Length > 0))
        {
            yield return new("column_match", IsExact ? "exact" : "contains");
        }

        if (Offset > 0)
        {
            yield return new("offset", Offset.ToString(CultureInfo.InvariantCulture));
        }
    }
}

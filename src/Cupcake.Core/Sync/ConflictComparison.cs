using Cupcake.Core.Metadata;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks.Entities;

namespace Cupcake.Core.Sync;

public sealed record ConflictComparison(string Column, string Mine, string Server)
{
    public const string Unreadable = "The server's value can't be read right now.";
    public const string Same = "Your value and the server's value are the same now.";
    private const int ShownGroups = 5;

    internal static ConflictComparison Between(MetadataEdit edit, MetadataColumnDto server, string tableName, int sampleCount)
    {
        var theirs = RowFor(server);
        var mine = RowFor(server);
        Apply(edit, mine);
        var (myValues, theirValues) = (ColumnValues.BySample(mine, sampleCount), ColumnValues.BySample(theirs, sampleCount));
        var changed = Enumerable.Range(1, myValues.Count).Where(sample => myValues[sample - 1] != theirValues[sample - 1]).ToList();
        var column = Describe(mine.Title, tableName);
        if (changed.Count > 0)
        {
            return new ConflictComparison(column, $"Yours: {List(myValues)}", $"Server: {List(theirValues)}");
        }

        var (myDefault, theirDefault) = (ColumnValues.DefaultOf(mine), ColumnValues.DefaultOf(theirs));
        return myDefault == theirDefault
            ? new ConflictComparison(column, "", Same)
            : new ConflictComparison(column, $"Yours: {Value(myDefault)} · default value", $"Server: {Value(theirDefault)} · default value");

        string List(IReadOnlyList<string> values) => Join(
            changed.GroupBy(sample => values[sample - 1]).Select(group => new ValueGroup(group.Key, [.. group])), sampleCount);
    }

    internal static ConflictComparison WithoutServer(MetadataEdit edit, string? columnTitle, string? tableName)
    {
        var mine = edit.Bulk is { } bulk
            ? Join(bulk.Updates.GroupBy(update => update.Value, update => update.SampleIndex).Select(group => new ValueGroup(group.Key, [.. group])), null)
            : edit.Samples is { } samples ? Join([new ValueGroup(edit.Single!.Value, samples)], null)
            : Value(edit.Single!.Value);
        return new ConflictComparison(Describe(columnTitle, tableName), $"Yours: {mine}", Unreadable);
    }

    private static CachedMetadataColumn RowFor(MetadataColumnDto dto)
    {
        var row = new CachedMetadataColumn
        {
            ServerId = dto.Id, MetadataTableServerId = 0, Name = dto.Name, DisplayName = dto.DisplayName, Type = dto.Type,
        };
        MetadataRows.ApplyValue(row, dto);
        return row;
    }

    private static void Apply(MetadataEdit edit, CachedMetadataColumn column)
    {
        if (edit.Bulk is { } bulk)
        {
            ColumnValues.SetSamples(column, bulk.Updates.ToDictionary(update => update.SampleIndex, update => update.Value));
            return;
        }

        var single = edit.Single!;
        if (edit.Samples is { } samples)
        {
            ColumnValues.SetSamples(column, [.. samples], single.Value);
            return;
        }

        ColumnValues.SetDefault(column, single.Value);
        if (single.ValueType == ColumnValueUpdateType.ReplaceAll)
        {
            column.Modifiers = [];
        }
    }

    private static string Describe(string? column, string? table) =>
        string.Join(" in ", new[] { column, table }.Where(name => !string.IsNullOrWhiteSpace(name)));

    private static string Join(IEnumerable<ValueGroup> groups, int? sampleCount)
    {
        var all = groups.ToList();
        var shown = all.Take(ShownGroups).Select(group =>
            $"{Value(group.Value)} · {(group.Samples.Count == sampleCount ? "all samples" : ColumnValues.Describe(group.Samples))}");
        return string.Join("; ", all.Count > ShownGroups ? shown.Append($"and {all.Count - ShownGroups} more") : shown);
    }

    private static string Value(string value) => string.IsNullOrWhiteSpace(value) ? "Empty" : value;
}

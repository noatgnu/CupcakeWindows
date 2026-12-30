using System.Collections.Immutable;
using Cupcake.Core.Networking.Dtos;

namespace Cupcake.Core.Networking.Metadata;

public abstract record ColumnOverrideChoice
{
    private ColumnOverrideChoice()
    {
    }

    public sealed record Existing(long ColumnId) : ColumnOverrideChoice;

    public sealed record CreateNew : ColumnOverrideChoice;

    public sealed record Ignore : ColumnOverrideChoice;
}

public sealed record ColumnOverrideOptions
{
    public bool UpdateValue { get; init; } = true;

    public bool UpdateModifiers { get; init; } = true;

    public bool NormalizeOntology { get; init; } = true;
}

public sealed class ColumnOverrideMapping
{
    private readonly ImmutableDictionary<int, ColumnOverrideChoice> choices;

    public ColumnOverrideMapping(ColumnOverrideSuggestion suggestion)
        : this(suggestion.FileHeaders, suggestion.TableColumns, SuggestedChoices(suggestion))
    {
    }

    private ColumnOverrideMapping(
        IReadOnlyList<ColumnOverrideFileHeader> headers,
        IReadOnlyList<ColumnOverrideTableColumn> tableColumns,
        ImmutableDictionary<int, ColumnOverrideChoice> choices)
    {
        Headers = headers;
        TableColumns = tableColumns;
        this.choices = choices;
    }

    public IReadOnlyList<ColumnOverrideFileHeader> Headers { get; }

    public IReadOnlyList<ColumnOverrideTableColumn> TableColumns { get; }

    public int MappedCount => choices.Values.Count(choice => choice is not ColumnOverrideChoice.Ignore);

    public int NewColumnCount => choices.Values.Count(choice => choice is ColumnOverrideChoice.CreateNew);

    public ColumnOverrideChoice Choice(int fileColIndex) =>
        choices.GetValueOrDefault(fileColIndex) ?? new ColumnOverrideChoice.Ignore();

    public ColumnOverrideMapping With(int fileColIndex, ColumnOverrideChoice choice)
    {
        var updated = choices;
        if (choice is ColumnOverrideChoice.Existing)
        {
            foreach (var (index, existing) in choices)
            {
                if (existing == choice && index != fileColIndex)
                {
                    updated = updated.SetItem(index, new ColumnOverrideChoice.Ignore());
                }
            }
        }

        return new ColumnOverrideMapping(Headers, TableColumns, updated.SetItem(fileColIndex, choice));
    }

    public string Label(ColumnOverrideChoice choice) => choice switch
    {
        ColumnOverrideChoice.Existing existing =>
            TableColumns.FirstOrDefault(column => column.ColumnId == existing.ColumnId)?.ColumnName ?? $"Column {existing.ColumnId}",
        ColumnOverrideChoice.CreateNew => "Create new column",
        _ => "Ignore",
    };

    public string WireJson()
    {
        var entries = Headers.Select(header => (header.FileColIndex, Choice: Choice(header.FileColIndex)))
            .Where(entry => entry.Choice is not ColumnOverrideChoice.Ignore)
            .Select(entry => entry.Choice is ColumnOverrideChoice.Existing existing
                ? $"{{\"fileColIndex\":{entry.FileColIndex},\"columnId\":{existing.ColumnId}}}"
                : $"{{\"fileColIndex\":{entry.FileColIndex},\"columnId\":null}}");
        return $"[{string.Join(',', entries)}]";
    }

    private static ImmutableDictionary<int, ColumnOverrideChoice> SuggestedChoices(ColumnOverrideSuggestion suggestion)
    {
        var known = suggestion.TableColumns.Select(column => column.ColumnId).ToHashSet();
        return suggestion.FileHeaders.ToImmutableDictionary(
            header => header.FileColIndex,
            header => suggestion.SuggestedMapping.FirstOrDefault(entry => entry.FileColIndex == header.FileColIndex) switch
            {
                null => new ColumnOverrideChoice.Ignore(),
                { ColumnId: null } => new ColumnOverrideChoice.CreateNew(),
                { ColumnId: { } id } when known.Contains(id) => new ColumnOverrideChoice.Existing(id),
                _ => (ColumnOverrideChoice)new ColumnOverrideChoice.Ignore(),
            });
    }
}

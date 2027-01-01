using System.Globalization;
using Cupcake.Core.Editing;
using Cupcake.Core.Metadata;
using Cupcake.Core.Metadata.Sheets;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;

namespace Cupcake.Core.Browsing.Records;

internal sealed class ColumnView
{
    private const string SourceName = "source name";
    private const int ShownGroups = 6;
    private readonly CachedMetadataColumn column;
    private readonly int sampleCount;
    private readonly ColumnRules rules;
    private readonly IReadOnlyList<ValueGroup> groups;
    private readonly Dictionary<string, string?> problems;
    private readonly bool isStuck;
    private readonly bool isWaiting;
    private readonly bool allWait;
    private readonly HashSet<int> waiting;

    public ColumnView(CachedMetadataColumn column, int sampleCount, IReadOnlyList<MetadataEdit> queued, ColumnRules rules, TermVerdicts? verdicts)
    {
        this.column = column;
        this.sampleCount = sampleCount;
        this.rules = rules;
        groups = sampleCount > 0 ? ColumnValues.Groups(column, sampleCount) : [new ValueGroup(ColumnValues.DefaultOf(column), [])];
        problems = groups.ToDictionary(group => group.Value, group => rules.ProblemWith(group.Value, verdicts));
        var moving = queued.Where(edit => !IsStuck(edit)).ToList();
        isStuck = moving.Count < queued.Count;
        isWaiting = moving.Count > 0;
        allWait = moving.Any(edit => edit.Samples is null);
        waiting = [.. moving.SelectMany(edit => edit.Samples ?? [])];
    }

    public CachedMetadataColumn Column => column;

    public static IEnumerable<(ColumnRules Rules, string Value)> ValuesOf(CachedMetadataColumn column, ColumnRules rules) =>
        column.Modifiers.Select(modifier => modifier.Value).Append(ColumnValues.DefaultOf(column)).Select(value => (rules, value));

    public required bool CanEditValue { get; init; }

    public RowList<EditOption> Tools { get; init; } = [];

    public required RowList<EditOption> Settings { get; init; }

    public bool NeedsAttention => IsMissing || IsInvalid || isStuck;

    public EntryItem Entry => new(column.Title, column.Title == column.Name ? column.Type : $"{column.Name} · {column.Type}")
    {
        Text = Lines(),
        Badges =
        [
            .. new[]
            {
                (isStuck, new Badge("Not saved on server", BadgeTone.Critical)),
                (IsInvalid, new Badge("Check value", BadgeTone.Critical)),
                (IsMissing, new Badge("Required", BadgeTone.Caution)),
                (!isStuck && isWaiting, new Badge("Pending sync", BadgeTone.Caution)),
                (column.StaffOnly, new Badge("Staff only")),
                (column.Readonly, new Badge("Read only")),
                (column.Hidden, new Badge("Hidden")),
            }.Where(badge => badge.Item1).Select(badge => badge.Item2),
        ],
        Edits =
        [
            .. CanEditValue
                ?
                [
                    new EditOption("Edit Value", new RecordEdit.EditColumnValue(column.ServerId)) { IsPrimary = true },
                    .. sampleCount > 0
                        ? [new EditOption("Edit Samples", new RecordEdit.EditSampleValues(column.ServerId)), .. Tools]
                        : Array.Empty<EditOption>(),
                ]
                : Array.Empty<EditOption>(),
            .. Settings,
        ],
    };

    public SheetColumn Sheet => new(
        column.ServerId, column.Title, column.Type, CanEditValue,
        [.. ColumnValues.BySample(column, sampleCount).Select((value, index) => new SheetCell(value, StateOf(value, index + 1), problems[value]))])
    {
        IsMandatory = column.Mandatory, IsStaffOnly = column.StaffOnly, IsReadOnly = column.Readonly, IsHidden = column.Hidden,
        Edits = CanEditValue && sampleCount > 0 ? [.. Tools, .. Settings] : Settings, Rules = rules,
    };

    private bool IsMissing => column is { Mandatory: true, Hidden: false } && groups.Any(group => string.IsNullOrWhiteSpace(group.Value));

    private bool IsInvalid => problems.Values.Any(problem => problem is not null);

    public static RowList<string> LabelsOf(IEnumerable<CachedMetadataColumn> columns, int sampleCount)
    {
        var names = columns.FirstOrDefault(column => column.Name.Equals(SourceName, StringComparison.OrdinalIgnoreCase)) is { } source
            ? ColumnValues.BySample(source, sampleCount)
            : [.. Enumerable.Repeat("", sampleCount)];
        return [.. names.Select((name, index) => string.IsNullOrWhiteSpace(name) ? $"Sample {index + 1}" : $"{index + 1} · {name.Trim()}")];
    }

    private static bool IsStuck(MetadataEdit edit) => edit.Entry.Status is OutboxEntryStatus.Conflict or OutboxEntryStatus.Rejected;

    private CellState StateOf(string value, int sample)
    {
        var text = value.Trim();
        return isStuck ? CellState.NotSaved
            : problems[value] is not null ? CellState.Invalid
            : text.Length == 0 && column is { Mandatory: true, Hidden: false } ? CellState.Required
            : allWait || waiting.Contains(sample) ? CellState.Waiting
            : text.Equals(ColumnValues.NotApplicable, StringComparison.OrdinalIgnoreCase)
                || text.Equals(ColumnValues.NotAvailable, StringComparison.OrdinalIgnoreCase) ? CellState.NotApplicable
            : !CanEditValue ? CellState.Locked
            : text.Length == 0 ? CellState.Empty
            : CellState.Filled;
    }

    private string Lines()
    {
        var lines = groups
            .Take(ShownGroups)
            .Select(group => string.Join(
                " · ",
                new[]
                {
                    string.IsNullOrWhiteSpace(group.Value) ? "Empty" : group.Value,
                    groups.Count > 1 ? ColumnValues.Describe(group.Samples) : sampleCount > 1 ? "all samples" : "",
                    problems[group.Value] ?? "",
                }.Where(text => text.Length > 0)));
        return string.Join(
            '\n',
            groups.Count > ShownGroups
                ? lines.Append(string.Create(CultureInfo.InvariantCulture, $"and {groups.Count - ShownGroups} more values"))
                : lines);
    }
}

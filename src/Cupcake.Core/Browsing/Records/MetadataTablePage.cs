using System.Globalization;
using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Editing;
using Cupcake.Core.Metadata;
using Cupcake.Core.Metadata.Sheets;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Browsing.Records;

internal sealed class MetadataTablePage(BrowseSource source, long serverId) : RecordPage(source)
{
    internal const string NeedsAttention = "needsAttention";
    internal const string Layout = "layout";
    internal const string Show = "show";
    private const string SourceName = "source name";
    private const int Grid = 0;
    private const int Grouped = 1;
    private const int StaffColumns = 2;
    private const int ShownGroups = 6;

    private IReadOnlyList<SamplePoolDto> poolDetails = [];

    public override async Task RefreshAsync(DetailChoices choices, bool includesNotes, CancellationToken cancellationToken = default)
    {
        if (Source.Sync is { } sync)
        {
            await sync.Records.MetadataTableAsync(serverId, cancellationToken).ConfigureAwait(false);
            poolDetails = await sync.Records.SamplePoolsAsync(serverId, cancellationToken).ConfigureAwait(false);
        }
    }

    public override void Remember(DetailChoices choices)
    {
        if (Source.Preferences is { } preferences && choices.TryGetValue(Layout, out var layout))
        {
            preferences.GroupsMetadataByColumn = layout == Grouped;
        }
    }

    internal static async Task<(CachedMetadataColumn Column, CachedMetadataTable Table)> RequireEditableAsync(
        NotebookContext context, Viewer viewer, long columnId, CancellationToken cancellationToken)
    {
        var column = await MetadataForms.RequireColumnAsync(context, columnId, cancellationToken).ConfigureAwait(false);
        var table = await MetadataForms.RequireTableAsync(context, column.MetadataTableServerId, cancellationToken).ConfigureAwait(false);
        return CanEdit(column, table, await CanEditStaffColumnsAsync(context, viewer, table, cancellationToken).ConfigureAwait(false))
            ? (column, table)
            : throw new SyncException("You can't edit this column.");
    }

    internal static async Task<IReadOnlyList<CachedMetadataColumn>> EditableColumnsAsync(
        NotebookContext context, Viewer viewer, CachedMetadataTable table, CancellationToken cancellationToken)
    {
        var editsStaffColumns = await CanEditStaffColumnsAsync(context, viewer, table, cancellationToken).ConfigureAwait(false);
        return
        [
            .. (await context.MetadataColumns
                .Where(row => row.MetadataTableServerId == table.ServerId && row.ServerId > 0)
                .OrderBy(row => row.ColumnPosition)
                .ThenBy(row => row.ServerId)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false)).Where(column => CanEdit(column, table, editsStaffColumns)),
        ];
    }

    private static bool CanEdit(CachedMetadataColumn column, CachedMetadataTable table, bool editsStaffColumns) =>
        table is { CanEdit: true, IsLocked: false } && column is { Readonly: false, Hidden: false } && (!column.StaffOnly || editsStaffColumns);

    private static async Task<bool> CanEditStaffColumnsAsync(
        NotebookContext context, Viewer viewer, CachedMetadataTable table, CancellationToken cancellationToken)
    {
        var job = await context.InstrumentJobs.FirstOrDefaultAsync(row => row.MetadataTableServerId == table.ServerId, cancellationToken)
            .ConfigureAwait(false);
        return job switch
        {
            null => viewer.IsStaff,
            { ServerId: null } => JobRights.Of(job, viewer).RunsJob,
            _ => job.CanEditStaffOnlyColumns,
        };
    }

    private protected override async Task<DetailPage?> ReadAsync(
        NotebookContext context, Viewer viewer, DetailChoices choices, CancellationToken cancellationToken)
    {
        if (await context.MetadataTables.FirstOrDefaultAsync(row => row.ServerId == serverId, cancellationToken).ConfigureAwait(false)
            is not { } table)
        {
            return null;
        }

        var columns = await context.MetadataColumns
            .Where(row => row.MetadataTableServerId == serverId)
            .OrderBy(row => row.ColumnPosition)
            .ThenBy(row => row.ServerId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var queued = (await context.OutboxEntries.ToListAsync(cancellationToken).ConfigureAwait(false))
            .Where(MetadataEdit.IsEdit)
            .Select(MetadataEdit.From)
            .ToLookup(edit => edit.ColumnServerId);
        var isOnServer = Source.Sync is not null;
        var canEdit = table.CanEdit && !table.IsLocked;
        var editsStaffColumns = await CanEditStaffColumnsAsync(context, viewer, table, cancellationToken).ConfigureAwait(false);
        var onlyAttention = choices.IsOn(NeedsAttention);
        var isGrid = (choices.TryGetValue(Layout, out var layout) ? layout : Source.Preferences?.GroupsMetadataByColumn == true ? Grouped : Grid) == Grid;
        var hasStaffColumns = columns.Any(column => column.StaffOnly);
        var shown = hasStaffColumns ? choices.Get(Show) : 0;
        var views = columns
            .Where(column => shown == 0 || column.StaffOnly == (shown == StaffColumns))
            .Where(column => column.Title.Contains(choices.Search.Trim(), StringComparison.CurrentCultureIgnoreCase))
            .Select(column => new ColumnView(column, table.SampleCount, [.. queued[column.ServerId]])
            {
                CanEditValue = CanEdit(column, table, editsStaffColumns),
                Settings = canEdit && (!column.StaffOnly || editsStaffColumns) && isOnServer && column.ServerId > 0
                    ?
                    [
                        .. CanEdit(column, table, editsStaffColumns)
                            ? [new EditOption("Find & Replace", new RecordEdit.ReplaceColumnValue(column.ServerId))]
                            : Array.Empty<EditOption>(),
                        new EditOption("Column Settings", new RecordEdit.EditMetadataColumn(column.ServerId)),
                        new EditOption("Remove Column", new RecordEdit.RemoveMetadataColumn(column.ServerId)) { IsDestructive = true },
                    ]
                    : [],
            })
            .Where(view => !onlyAttention || view.NeedsAttention)
            .ToList();
        var emptyMessage = columns.Count == 0 ? "No columns."
            : views.Count > 0 ? table.SampleCount == 0 ? "This table has no samples." : ""
            : onlyAttention ? "No columns need attention."
            : "No columns match.";
        var pools = await SamplePoolsPage.PoolsAsync(context, serverId, cancellationToken).ConfigureAwait(false);
        EditOption[] openingPools = isGrid
            ? [new EditOption($"Sample Pools ({pools.Count})", new RecordEdit.OpenSamplePools(serverId)) { IsPrimary = true }]
            : [];
        EditOption[] adding = canEdit && isOnServer ? [new EditOption("Add Column", new RecordEdit.AddMetadataColumn(serverId)) { IsPrimary = true }] : [];
        var empty = MetadataSummary.EmptyRequiredCells(columns, table.SampleCount);
        return new DetailPage(
            table.Name,
            [
                new DetailSection("Info", [
                    .. table.IsLocked ? [new NoticeItem("This metadata table is locked and read-only.", BadgeTone.Caution)] : Array.Empty<DetailItem>(),
                    .. string.IsNullOrWhiteSpace(table.TableDescription) ? [] : new[] { new FieldItem("Description", table.TableDescription) },
                    new FieldItem("Samples", table.SampleCount.ToString(CultureInfo.InvariantCulture)),
                    new FieldItem("Version", table.Version),
                    new FieldItem("Owner", string.IsNullOrEmpty(table.OwnerUsername) ? "None" : table.OwnerUsername),
                    new FieldItem("Lab Group", string.IsNullOrEmpty(table.LabGroupName) ? "None" : table.LabGroupName),
                    new FieldItem(
                        "Required Empty Cells", empty.ToString(CultureInfo.InvariantCulture), empty > 0 ? BadgeTone.Caution : BadgeTone.Good),
                ]),
                new DetailSection($"Columns ({views.Count})", [.. views.Select(view => view.Entry)])
                {
                    EmptyMessage = emptyMessage, Edits = [.. adding],
                },
                .. SamplePoolsPage.Sections(table, pools, poolDetails, views.Select(view => view.Column), canEdit && isOnServer),
            ])
        {
            Badges =
            [
                .. table.IsLocked ? [new Badge("Locked", BadgeTone.Caution)] : Array.Empty<Badge>(),
                .. table.IsPublished ? [new Badge("Published", BadgeTone.Good)] : Array.Empty<Badge>(),
            ],
            Edits = table.CanEdit && isOnServer
                ?
                [
                    .. isGrid ? adding : [],
                    .. openingPools,
                    new EditOption("Edit Table", new RecordEdit.EditMetadataTable(serverId)) { IsPrimary = true },
                    .. canEdit
                        ? [new EditOption("Remove Samples", new RecordEdit.RemoveSamples(serverId)) { IsDestructive = true }]
                        : Array.Empty<EditOption>(),
                ]
                : [.. openingPools],
            Choices =
            [
                new DetailChoice(Layout, "Layout", ["Grid", "Grouped"], isGrid ? Grid : Grouped),
                .. hasStaffColumns
                    ? [new DetailChoice(Show, "Show", ["All columns", "User columns", "Staff columns"], shown)]
                    : Array.Empty<DetailChoice>(),
                new DetailChoice(NeedsAttention, "Only columns that need attention", [], onlyAttention ? 1 : 0),
            ],
            ShowsGrid = isGrid,
            Sheet = new SheetTable(serverId, [.. views.Select(view => view.Sheet)], LabelsOf(columns, table.SampleCount), canEdit)
            {
                EmptyMessage = emptyMessage,
            },
        };
    }

    private static RowList<string> LabelsOf(IEnumerable<CachedMetadataColumn> columns, int sampleCount)
    {
        var names = columns.FirstOrDefault(column => column.Name.Equals(SourceName, StringComparison.OrdinalIgnoreCase)) is { } source
            ? ColumnValues.BySample(source, sampleCount)
            : [.. Enumerable.Repeat("", sampleCount)];
        return [.. names.Select((name, index) => string.IsNullOrWhiteSpace(name) ? $"Sample {index + 1}" : $"{index + 1} · {name.Trim()}")];
    }

    private sealed class ColumnView
    {
        private readonly CachedMetadataColumn column;
        private readonly int sampleCount;
        private readonly ColumnRules rules;
        private readonly IReadOnlyList<ValueGroup> groups;
        private readonly Dictionary<string, string?> problems;
        private readonly bool isStuck;
        private readonly bool isWaiting;
        private readonly bool allWait;
        private readonly HashSet<int> waiting;

        public ColumnView(CachedMetadataColumn column, int sampleCount, IReadOnlyList<MetadataEdit> queued)
        {
            this.column = column;
            this.sampleCount = sampleCount;
            rules = ColumnRules.Of(column);
            groups = sampleCount > 0 ? ColumnValues.Groups(column, sampleCount) : [new ValueGroup(ColumnValues.DefaultOf(column), [])];
            problems = groups.ToDictionary(group => group.Value, group => rules.ProblemWith(group.Value));
            var moving = queued.Where(edit => !IsStuck(edit)).ToList();
            isStuck = moving.Count < queued.Count;
            isWaiting = moving.Count > 0;
            allWait = moving.Any(edit => edit.Samples is null);
            waiting = [.. moving.SelectMany(edit => edit.Samples ?? [])];
        }

        public CachedMetadataColumn Column => column;

        public required bool CanEditValue { get; init; }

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
                            ? [new EditOption("Edit Samples", new RecordEdit.EditSampleValues(column.ServerId)), Autofill]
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
            Edits = CanEditValue && sampleCount > 0 ? [Autofill, .. Settings] : Settings, Rules = rules,
        };

        private EditOption Autofill => new("Autofill", new RecordEdit.AutofillColumn(column.ServerId));

        private bool IsMissing => column is { Mandatory: true, Hidden: false } && groups.Any(group => string.IsNullOrWhiteSpace(group.Value));

        private bool IsInvalid => problems.Values.Any(problem => problem is not null);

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
}

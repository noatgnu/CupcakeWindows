using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Editing;
using Cupcake.Core.Metadata.Sheets;
using Cupcake.Core.Metadata;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Networking;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Reference;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;
using System.Globalization;

namespace Cupcake.Core.Browsing.Records;

internal sealed class MetadataTablePage(BrowseSource source, long serverId) : NotebookPage(source)
{
    internal const string NeedsAttention = "needsAttention";
    internal const string Layout = "layout";
    internal const string Show = "show";
    private const int Grid = 0;
    private const int Grouped = 1;
    private const int StaffColumns = 2;

    private IReadOnlyList<SamplePoolDto> poolDetails = [];
    private readonly TaskList tasks = new(source);

    public override ReferenceStore? Reference => Source.OfflineTerms.Store;

    public override IReadOnlyList<LiveTopic> Topics => [LiveTopic.Notifications];

    public override async Task RefreshAsync(DetailChoices choices, bool includesNotes, CancellationToken cancellationToken = default)
    {
        if (Source.Sync is { } sync)
        {
            try
            {
                await tasks.LoadAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (ApiException)
            {
            }

            await sync.Records.MetadataTableAsync(serverId, cancellationToken).ConfigureAwait(false);
            poolDetails = await sync.Records.SamplePoolsAsync(serverId, cancellationToken).ConfigureAwait(false);
        }
    }

    public override async Task<bool> FollowAsync(LiveEvent change, CancellationToken cancellationToken = default) =>
        change is LiveEvent.TableChanged table
            ? table.TableServerId == serverId
            : await tasks.FollowAsync(change, cancellationToken).ConfigureAwait(false);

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

    internal static async Task<bool> CanEditStaffColumnsAsync(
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
        var templates = await Source.OfflineTerms.TemplatesAsync(columns.Select(column => column.Name), cancellationToken).ConfigureAwait(false);
        var rules = columns.ToDictionary(column => column.ServerId, column => ColumnRules.Of(column, templates.GetValueOrDefault(column.Name)));
        var verdicts = new TermVerdicts();
        await Source.OfflineTerms.CheckAsync(
            verdicts, columns.SelectMany(column => ColumnView.ValuesOf(column, rules[column.ServerId])), cancellationToken).ConfigureAwait(false);
        var onlyAttention = choices.IsOn(NeedsAttention);
        var isGrid = (choices.TryGetValue(Layout, out var layout) ? layout : Source.Preferences?.GroupsMetadataByColumn == true ? Grouped : Grid) == Grid;
        var hasStaffColumns = columns.Any(column => column.StaffOnly);
        var shown = hasStaffColumns ? choices.Get(Show) : 0;
        var views = columns
            .Where(column => shown == 0 || column.StaffOnly == (shown == StaffColumns))
            .Where(column => column.Title.Contains(choices.Search.Trim(), StringComparison.CurrentCultureIgnoreCase))
            .Select(column => new ColumnView(column, table.SampleCount, [.. queued[column.ServerId]], rules[column.ServerId], verdicts)
            {
                CanEditValue = CanEdit(column, table, editsStaffColumns),
                Tools = [new EditOption("Autofill", new RecordEdit.AutofillColumn(column.ServerId))],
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
        var change = Source.Sync?.Records.Tasks.ChangeTo(serverId);
        var openTasks = tasks.Rows.Count(task => !task.IsTerminal || task.Status == "FAILURE");
        EditOption[] files = !isOnServer ? []
            :
            [
                .. columns.Count > 0 ? [new EditOption("Export", new RecordEdit.ExportTable(serverId))] : Array.Empty<EditOption>(),
                .. canEdit
                    ?
                    [
                        new EditOption("Import SDRF", new RecordEdit.ImportTable(serverId)),
                        new EditOption("Validate SDRF", new RecordEdit.ValidateTable(serverId)),
                        new EditOption("Override Columns from File", new RecordEdit.OverrideColumns(serverId)),
                        new EditOption("Reorder by Schema", new RecordEdit.ReorderColumns(serverId)),
                        new EditOption("Share", new RecordEdit.ShareTable(serverId)),
                    ]
                    : Array.Empty<EditOption>(),
                new EditOption(
                    openTasks > 0 ? string.Create(CultureInfo.InvariantCulture, $"Async Tasks ({openTasks})") : "Async Tasks", new RecordEdit.OpenServerTasks()),
            ];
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
                .. change is not null ? [new Badge(change, BadgeTone.Caution)] : Array.Empty<Badge>(),
                .. table.IsLocked ? [new Badge("Locked", BadgeTone.Caution)] : Array.Empty<Badge>(),
                .. table.IsPublished ? [new Badge("Published", BadgeTone.Good)] : Array.Empty<Badge>(),
            ],
            Edits = table.CanEdit && isOnServer
                ?
                [
                    .. isGrid ? adding : [],
                    .. openingPools,
                    new EditOption("Edit Table", new RecordEdit.EditMetadataTable(serverId)) { IsPrimary = true },
                    .. files,
                    .. canEdit
                        ? [new EditOption("Remove Samples", new RecordEdit.RemoveSamples(serverId)) { IsDestructive = true }]
                        : Array.Empty<EditOption>(),
                ]
                : [.. openingPools, .. files],
            Choices =
            [
                new DetailChoice(Layout, "Layout", ["Grid", "Grouped"], isGrid ? Grid : Grouped),
                .. hasStaffColumns
                    ? [new DetailChoice(Show, "Show", ["All columns", "User columns", "Staff columns"], shown)]
                    : Array.Empty<DetailChoice>(),
                new DetailChoice(NeedsAttention, "Only columns that need attention", [], onlyAttention ? 1 : 0),
            ],
            ShowsGrid = isGrid,
            Sheet = new SheetTable(serverId, [.. views.Select(view => view.Sheet)], ColumnView.LabelsOf(columns, table.SampleCount), canEdit)
            {
                EmptyMessage = emptyMessage,
            },
        };
    }
}

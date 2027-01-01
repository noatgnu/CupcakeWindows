using System.Globalization;
using Cupcake.Core.Editing;
using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Browsing.Records;

internal sealed class MetadataTablesPage(BrowseSource source) : NotebookPage(source)
{
    internal const string Group = "labGroup";
    internal const string Shared = "shared";
    internal const string Everything = "adminView";
    internal const string ByColumn = "byColumn";
    internal const string ColumnName = "columnName";
    internal const string ColumnValue = "columnValue";
    internal const string ColumnType = "columnType";
    internal const string Exact = "exact";
    internal const string Page = "page";
    private const int PageSize = 25;
    private const string NotLoaded = "Metadata tables are shown when Cupcake can reach the server.";
    private static readonly TimeSpan TypingPause = TimeSpan.FromMilliseconds(300);
    private MetadataTableSearch? searched;
    private PaginatedResponse<MetadataTableDto>? found;
    private string problem = "";
    private (MetadataTableSearch, int, bool) filters = (new MetadataTableSearch(), 0, false);
    private int shownPage;
    private int seen;

    public override IReadOnlyList<LiveTopic> Topics => [LiveTopic.Notifications];

    public override async Task RefreshAsync(DetailChoices choices, bool includesNotes, CancellationToken cancellationToken = default)
    {
        var search = await SearchForAsync(choices, cancellationToken).ConfigureAwait(false);
        if (includesNotes || found is null || search != searched || seen != Source.MetadataTableChanges)
        {
            await FindAsync(search, cancellationToken).ConfigureAwait(false);
        }
    }

    public override Task<bool> FollowAsync(LiveEvent change, CancellationToken cancellationToken = default)
    {
        var isListed = change is LiveEvent.TableChanged table && found?.Results.Any(row => row.Id == table.TableServerId) == true;
        if (isListed)
        {
            Source.MetadataTableChanges++;
        }

        return Task.FromResult(isListed);
    }

    public override async Task<DetailPage?> LoadAsync(DetailChoices choices, CancellationToken cancellationToken = default)
    {
        if (searched is not null && Source.IsConnected)
        {
            var search = await SearchForAsync(choices, cancellationToken).ConfigureAwait(false);
            if (search != searched || seen != Source.MetadataTableChanges)
            {
                if (search != searched)
                {
                    await Task.Delay(TypingPause, cancellationToken).ConfigureAwait(false);
                }

                try
                {
                    await FindAsync(search, cancellationToken).ConfigureAwait(false);
                }
                catch (ApiException)
                {
                }
            }
        }

        return await base.LoadAsync(choices, cancellationToken).ConfigureAwait(false);
    }

    private protected override async Task<DetailPage?> ReadAsync(
        NotebookContext context, Viewer viewer, DetailChoices choices, CancellationToken cancellationToken)
    {
        var labGroups = await GroupsAsync(context, cancellationToken).ConfigureAwait(false);
        var byColumn = choices.IsOn(ByColumn);
        var count = found?.Count ?? 0;
        return new DetailPage(
            "Metadata Tables",
            [
                new DetailSection($"Tables ({count.ToString(CultureInfo.InvariantCulture)})", [.. (found?.Results ?? []).Select(Row)])
                {
                    EmptyMessage = problem.Length > 0 ? problem
                        : found is not null ? "No metadata tables found."
                        : Source.IsConnected ? "Loading tables…"
                        : NotLoaded,
                },
            ])
        {
            SearchHint = "Search by name, description or owner",
            Edits = Source.Sync is null ? [] : [new EditOption("New Table from Template", new RecordEdit.NewMetadataTable()) { IsPrimary = true }],
            Choices =
            [
                new DetailChoice(Group, "Lab group", ["Any lab group", .. labGroups.Select(row => row.Name)], choices.Get(Group)),
                new DetailChoice(Shared, "Show shared with me", [], choices.Get(Shared)),
                .. viewer.IsStaff
                    ? [new DetailChoice(Everything, "Admin view (all tables)", [], choices.Get(Everything))]
                    : Array.Empty<DetailChoice>(),
                new DetailChoice(ByColumn, "Search by column content", [], choices.Get(ByColumn)),
                .. byColumn
                    ?
                    [
                        new DetailChoice(ColumnName, "Column name", [], 0) { IsText = true },
                        new DetailChoice(ColumnValue, "Column value", [], 0) { IsText = true },
                        new DetailChoice(ColumnType, "Column type", [], 0) { IsText = true },
                        new DetailChoice(Exact, "Exact match", [], choices.Get(Exact)),
                    ]
                    : Array.Empty<DetailChoice>(),
                .. count > PageSize ? [new DetailChoice(Page, "Page", [.. Pages(count)], shownPage)] : Array.Empty<DetailChoice>(),
            ],
        };
    }

    private static Task<List<LabGroupName>> GroupsAsync(NotebookContext context, CancellationToken cancellationToken) => context.LabGroups
        .OrderBy(row => row.Name)
        .ThenBy(row => row.ServerId)
        .Select(row => new LabGroupName(row.ServerId, row.Name))
        .ToListAsync(cancellationToken);

    private static IEnumerable<string> Pages(int count)
    {
        for (var start = 0; start < count; start += PageSize)
        {
            yield return string.Create(CultureInfo.InvariantCulture, $"{start + 1}–{Math.Min(start + PageSize, count)} of {count}");
        }
    }

    private static LinkItem Row(MetadataTableDto table) => new(table.Name, new RecordLink.MetadataTable(table.Id))
    {
        Detail = string.Join(
            " · ",
            new[]
            {
                string.Create(CultureInfo.InvariantCulture, $"{table.ColumnCount} column{(table.ColumnCount == 1 ? "" : "s")}"),
                table.SampleRange, table.OwnerUsername,
            }.Where(text => !string.IsNullOrEmpty(text))),
        Badges =
        [
            .. table.IsLocked ? [new Badge("Locked", BadgeTone.Caution)] : Array.Empty<Badge>(),
            .. table.IsPublished ? [new Badge("Published", BadgeTone.Good)] : Array.Empty<Badge>(),
        ],
        Edits =
        [
            .. table.CanEdit ? [new EditOption("Edit", new RecordEdit.EditMetadataTable(table.Id))] : Array.Empty<EditOption>(),
            .. table.CanDelete ?? table.CanEdit
                ? [new EditOption("Delete", new RecordEdit.DeleteMetadataTable(table.Id, table.Name)) { IsDestructive = true }]
                : Array.Empty<EditOption>(),
        ],
    };

    private async Task<MetadataTableSearch> SearchForAsync(DetailChoices choices, CancellationToken cancellationToken)
    {
        var byColumn = choices.IsOn(ByColumn);
        var (group, everything) = (choices.Get(Group), choices.IsOn(Everything));
        var search = new MetadataTableSearch
        {
            Text = choices.Search.Trim(),
            IncludesShared = choices.IsOn(Shared),
            ColumnName = byColumn ? choices.Text(ColumnName) : "",
            ColumnValue = byColumn ? choices.Text(ColumnValue) : "",
            ColumnType = byColumn ? choices.Text(ColumnType) : "",
            IsExact = byColumn && choices.IsOn(Exact),
        };
        if (filters != (search, group, everything))
        {
            filters = (search, group, everything);
            choices[Page] = 0;
        }

        search = search with { Offset = choices.Get(Page) * PageSize };
        return await Source.ReadAsync(
            async (context, viewer) => search with
            {
                LabGroup = group == 0
                    ? null
                    : (await GroupsAsync(context, cancellationToken).ConfigureAwait(false)).ElementAtOrDefault(group - 1)?.ServerId,
                IncludesEverything = everything && viewer.IsStaff,
            },
            cancellationToken).ConfigureAwait(false);
    }

    private async Task FindAsync(MetadataTableSearch search, CancellationToken cancellationToken)
    {
        var changes = Source.MetadataTableChanges;
        var offset = search.Offset;
        PaginatedResponse<MetadataTableDto>? page = null;
        var failure = "";
        try
        {
            await Source.OnServerAsync(
                async (_, services, running) =>
                {
                    page = await services.Columns.FindTablesAsync(search, PageSize, running).ConfigureAwait(false);
                    if (page.Results.Count == 0 && page.Count > 0 && offset > 0)
                    {
                        offset = (page.Count - 1) / PageSize * PageSize;
                        page = await services.Columns.FindTablesAsync(search with { Offset = offset }, PageSize, running).ConfigureAwait(false);
                    }
                },
                cancellationToken).ConfigureAwait(false);
        }
        catch (ApiException exception)
        {
            (page, failure) = (null, exception.UserFacingMessage);
            throw;
        }
        finally
        {
            if (!cancellationToken.IsCancellationRequested)
            {
                (found, problem, searched, shownPage, seen) = (page, failure, search, offset / PageSize, changes);
            }
        }
    }

    private sealed record LabGroupName(long ServerId, string Name);
}

using System.Globalization;
using Cupcake.Core.Editing;
using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Browsing.Records;

internal sealed class ColumnTemplatesPage(BrowseSource source) : NotebookPage(source)
{
    internal const string View = "view";
    internal const string Group = "labGroup";
    internal const string Visibility = "visibility";
    internal const string Sort = "sort";
    internal const string Descending = "descending";
    private const int MinimumSearch = 3;
    private const int GroupLimit = 20;
    private const string NotLoaded = "Column templates are shown when Cupcake can reach the server.";
    private static readonly TimeSpan TypingPause = TimeSpan.FromMilliseconds(300);
    private static readonly string[] Visibilities = ["private", "group", "public"];
    private IReadOnlyList<MetadataColumnTemplateDto>? mine;
    private PaginatedResponse<GroupedColumnTemplateDto>? groups;
    private string searched = "";
    private string problem = "";
    private int seen;

    public override Task RefreshAsync(DetailChoices choices, bool includesNotes, CancellationToken cancellationToken = default)
    {
        searched = "";
        return LoadMineAsync(cancellationToken);
    }

    public override async Task<DetailPage?> LoadAsync(DetailChoices choices, CancellationToken cancellationToken = default)
    {
        if (mine is not null && seen != Source.ColumnTemplateChanges && Source.IsConnected)
        {
            try
            {
                searched = "";
                await LoadMineAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (ApiException)
            {
            }
        }

        if (IsGrouped(choices))
        {
            await SearchAsync(choices.Search.Trim(), cancellationToken).ConfigureAwait(false);
        }

        return await base.LoadAsync(choices, cancellationToken).ConfigureAwait(false);
    }

    private protected override async Task<DetailPage?> ReadAsync(
        NotebookContext context, Viewer viewer, DetailChoices choices, CancellationToken cancellationToken)
    {
        var isGrouped = IsGrouped(choices);
        var labGroups = await context.LabGroups.OrderBy(row => row.Name).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new DetailPage("My Column Templates", [isGrouped ? Grouped(choices.Search.Trim()) : Flat()])
        {
            SearchHint = isGrouped ? "Column name (3+ characters)" : "Search by name or column",
            Edits = Source.Sync is null ? [] : [new EditOption("New Template", new RecordEdit.NewColumnTemplate()) { IsPrimary = true }],
            Choices =
            [
                new DetailChoice(View, "View", ["My Templates", "Grouped"], choices.Get(View)),
                .. isGrouped ? Array.Empty<DetailChoice>() :
                [
                    new DetailChoice(Group, "Lab group", ["Any lab group", .. labGroups.Select(row => row.Name)], choices.Get(Group)),
                    new DetailChoice(
                        Visibility, "Visibility", ["Any visibility", .. Visibilities.Select(ColumnTemplateRows.VisibilityOf)], choices.Get(Visibility)),
                    new DetailChoice(
                        Sort, "Sort by", ["Sort by name", "Sort by column name", "Sort by type", "Sort by visibility"], choices.Get(Sort)),
                    new DetailChoice(Descending, "Descending", [], choices.Get(Descending)),
                ],
            ],
        };

        DetailSection Flat()
        {
            var search = choices.Search.Trim();
            var labGroup = labGroups.ElementAtOrDefault(choices.Get(Group) - 1)?.ServerId;
            var visibility = Visibilities.ElementAtOrDefault(choices.Get(Visibility) - 1);
            Func<MetadataColumnTemplateDto, string> key = choices.Get(Sort) switch
            {
                1 => template => template.ColumnName,
                2 => template => template.ColumnType,
                3 => template => ColumnTemplateRows.VisibilityOf(template.Visibility),
                _ => template => template.Name,
            };
            var found = (mine ?? [])
                .Where(template => template.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                    || template.ColumnName.Contains(search, StringComparison.CurrentCultureIgnoreCase))
                .Where(template => labGroup is null || template.LabGroup == labGroup)
                .Where(template => visibility is null || template.Visibility == visibility);
            List<MetadataColumnTemplateDto> shown =
            [
                .. choices.IsOn(Descending)
                    ? found.OrderByDescending(key, StringComparer.CurrentCultureIgnoreCase)
                    : found.OrderBy(key, StringComparer.CurrentCultureIgnoreCase),
            ];
            return new DetailSection($"My Templates ({shown.Count.ToString(CultureInfo.InvariantCulture)})", [.. shown.Select(ColumnTemplateRows.Entry)])
            {
                EmptyMessage = mine is null ? NotLoaded : mine.Count == 0 ? "No column templates yet." : "No templates match these filters.",
            };
        }
    }

    private static bool IsGrouped(DetailChoices choices) => choices.IsOn(View);

    private DetailSection Grouped(string search)
    {
        var found = search.Length < MinimumSearch ? null : groups;
        return new DetailSection(
            found is { Results.Count: > 0 } && found.Count > found.Results.Count
                ? string.Create(CultureInfo.InvariantCulture, $"Results (first {found.Results.Count} of {found.Count})")
                : "Results",
            [
                .. (found?.Results ?? []).Select(group => new LinkItem(
                    group.SampleTemplate?.Name is { Length: > 0 } name ? name : group.ColumnName,
                    new RecordLink.ColumnTemplateGroup(group.ColumnName, group.ColumnType))
                {
                    Detail = string.Create(
                        CultureInfo.InvariantCulture, $"{group.ColumnName} · {group.SchemaCount} template{(group.SchemaCount == 1 ? "" : "s")}"),
                }),
            ])
        {
            EmptyMessage = search.Length < MinimumSearch ? "Type at least 3 characters to search across every schema."
                : problem.Length > 0 ? problem
                : "No matching columns found.",
        };
    }

    private async Task LoadMineAsync(CancellationToken cancellationToken)
    {
        var changes = Source.ColumnTemplateChanges;
        await Source.OnServerAsync(
            async (connection, _, running) => mine = await connection.GetAsync<IReadOnlyList<MetadataColumnTemplateDto>>(
                "column-templates/my_templates/", running).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
        seen = changes;
    }

    private async Task SearchAsync(string search, CancellationToken cancellationToken)
    {
        if (search == searched || search.Length < MinimumSearch)
        {
            return;
        }

        if (!Source.IsConnected)
        {
            (groups, problem) = (null, NotLoaded);
            return;
        }

        await Task.Delay(TypingPause, cancellationToken).ConfigureAwait(false);
        try
        {
            PaginatedResponse<GroupedColumnTemplateDto>? found = null;
            await Source.OnServerAsync(
                async (connection, _, running) => found = await connection.Client.GetAsync<PaginatedResponse<GroupedColumnTemplateDto>>(
                    "column-templates/grouped_by_column/",
                    [new("search", search), new("limit", GroupLimit.ToString(CultureInfo.InvariantCulture))],
                    cancellationToken: running).ConfigureAwait(false),
                cancellationToken).ConfigureAwait(false);
            (groups, problem) = (found, "");
        }
        catch (ApiException exception)
        {
            (groups, problem) = (null, exception.UserFacingMessage);
        }

        searched = search;
    }
}

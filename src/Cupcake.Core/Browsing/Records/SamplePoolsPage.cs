using System.Globalization;
using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Editing;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Browsing.Records;

internal sealed class SamplePoolsPage(BrowseSource source, long tableId) : NotebookPage(source)
{
    private IReadOnlyList<SamplePoolDto> details = [];

    public override async Task RefreshAsync(DetailChoices choices, bool includesNotes, CancellationToken cancellationToken = default)
    {
        if (Source.Sync is { } sync)
        {
            details = await sync.Records.SamplePoolsAsync(tableId, cancellationToken).ConfigureAwait(false);
        }
    }

    internal static Task<List<CachedSamplePool>> PoolsAsync(NotebookContext context, long tableId, CancellationToken cancellationToken) =>
        context.SamplePools.Where(row => row.MetadataTableServerId == tableId).OrderBy(row => row.PoolName).ToListAsync(cancellationToken);

    internal static IEnumerable<DetailSection> Sections(
        CachedMetadataTable table, IReadOnlyList<CachedSamplePool> pools, IReadOnlyList<SamplePoolDto> details,
        IEnumerable<CachedMetadataColumn> columns, bool canEdit)
    {
        yield return new DetailSection("Sample Pools", [.. pools.Select(pool => Entry(pool, canEdit))])
        {
            EmptyMessage = "No sample pools.",
            Edits = canEdit && table.SampleCount > 0
                ? [new EditOption("New Sample Pool", new RecordEdit.NewSamplePool(table.ServerId)) { IsPrimary = true }]
                : [],
        };
        var shown = columns.ToList();
        foreach (var pool in pools)
        {
            if (details.FirstOrDefault(detail => detail.Id == pool.ServerId)?.MetadataColumns is { Count: > 0 } values)
            {
                yield return new DetailSection(
                    $"Values of {pool.PoolName}",
                    [
                        .. shown.Select(column => new FieldItem(
                            column.Title,
                            values.FirstOrDefault(value => value.Name == column.Name)?.Value is { Length: > 0 } text ? text : "-")),
                    ]);
            }
        }
    }

    private protected override async Task<DetailPage?> ReadAsync(
        NotebookContext context, Viewer viewer, DetailChoices choices, CancellationToken cancellationToken)
    {
        if (await context.MetadataTables.FirstOrDefaultAsync(row => row.ServerId == tableId, cancellationToken).ConfigureAwait(false)
            is not { } table)
        {
            return null;
        }

        var columns = await context.MetadataColumns
            .Where(row => row.MetadataTableServerId == tableId)
            .OrderBy(row => row.ColumnPosition)
            .ThenBy(row => row.ServerId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var pools = await PoolsAsync(context, tableId, cancellationToken).ConfigureAwait(false);
        var canEdit = table is { CanEdit: true, IsLocked: false } && Source.Sync is not null;
        return new DetailPage($"Sample Pools of {table.Name}", [.. Sections(table, pools, details, columns, canEdit)]);
    }

    private static EntryItem Entry(CachedSamplePool pool, bool canEdit) =>
        new(pool.PoolName, pool.TotalSamples == 1 ? "1 sample" : $"{pool.TotalSamples.ToString(CultureInfo.InvariantCulture)} samples")
        {
            Text = string.Join('\n', new[]
            {
                pool.PoolDescription ?? "",
                pool.PooledOnlySamples.Count > 0 ? $"Only in this pool: {SampleIndexes.Write(pool.PooledOnlySamples)}" : "",
                pool.PooledAndIndependentSamples.Count > 0 ? $"Also on their own: {SampleIndexes.Write(pool.PooledAndIndependentSamples)}" : "",
            }.Where(text => text.Length > 0)),
            Badges = pool.IsReference ? [new Badge("Reference")] : [],
            Edits = canEdit
                ?
                [
                    new EditOption("Edit Sample Pool", new RecordEdit.EditSamplePool(pool.ServerId)) { IsPrimary = true },
                    new EditOption("Delete Sample Pool", new RecordEdit.DeleteSamplePool(pool.ServerId)) { IsDestructive = true },
                ]
                : [],
        };
}

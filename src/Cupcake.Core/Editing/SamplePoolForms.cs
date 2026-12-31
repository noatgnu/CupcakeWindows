using Cupcake.Core.Browsing;
using Cupcake.Core.Browsing.Records;
using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Editing;

internal sealed class SamplePoolForms(BrowseSource source)
{
    private const string Name = "name";
    private const string Description = "description";
    private const string Reference = "reference";
    private const string PooledOnly = "pooledOnly";
    private const string Independent = "independent";

    public static EditForm Open(long tableId) => new()
    {
        Title = "Sample Pools",
        SubmitLabel = "Open",
        RunsAtOnce = true,
        Submit = (_, _) => Task.FromResult(new EditResult(new RecordLink.SamplePools(tableId))),
    };

    public async Task<EditForm> NewAsync(long tableId, CancellationToken cancellationToken) =>
        Form(await ReadTableAsync(tableId, cancellationToken).ConfigureAwait(false), null);

    public async Task<EditForm> EditAsync(long poolId, CancellationToken cancellationToken)
    {
        var pool = await ReadPoolAsync(poolId, cancellationToken).ConfigureAwait(false);
        return Form(await ReadTableAsync(pool.MetadataTableServerId, cancellationToken).ConfigureAwait(false), pool);
    }

    public async Task<EditForm> DeleteAsync(long poolId, CancellationToken cancellationToken)
    {
        var pool = await ReadPoolAsync(poolId, cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Delete Sample Pool?",
            Message = $"\"{pool.PoolName}\" will be deleted. Its samples stay in the table. This can't be undone.",
            SubmitLabel = "Delete",
            IsDestructive = true,
            Submit = (_, token) => SaveAsync(
                pool.MetadataTableServerId, (connection, running) => connection.DeleteAsync($"sample-pools/{poolId}/", running), token),
        };
    }

    private EditForm Form(CachedMetadataTable table, CachedSamplePool? pool) => new()
    {
        Title = pool is null ? "New Sample Pool" : "Edit Sample Pool",
        Destination = table.Name,
        Message = $"Samples 1 to {table.SampleCount} are available on this table.",
        SubmitLabel = "Save",
        Fields =
        [
            new TextField(Name, "Pool name", pool?.PoolName ?? "") { IsRequired = true },
            new TextField(Description, "Description (optional)", pool?.PoolDescription ?? "") { IsMultiline = true },
            new SwitchField(Reference, "Reference pool", pool?.IsReference ?? false),
            new TextField(PooledOnly, "Samples only in this pool (for example 1-3, 5)", SampleRanges(pool?.PooledOnlySamples)),
            new TextField(Independent, "Samples in this pool and on their own (for example 6, 7)", SampleRanges(pool?.PooledAndIndependentSamples)),
        ],
        Check = values => ProblemWith(values, table.SampleCount),
        Submit = (values, token) => SaveAsync(
            table.ServerId,
            (connection, running) => pool is null
                ? connection.PostAsync<CreateSamplePoolRequest, SamplePoolDto>(
                    "sample-pools/",
                    new CreateSamplePoolRequest
                    {
                        MetadataTable = table.ServerId, PoolName = values.Text(Name), PoolDescription = values.Text(Description),
                        PooledOnlySamples = Samples(values, PooledOnly), PooledAndIndependentSamples = Samples(values, Independent),
                        IsReference = values.IsOn(Reference),
                    },
                    running)
                : connection.PatchAsync<UpdateSamplePoolRequest, SamplePoolDto>(
                    $"sample-pools/{pool.ServerId}/",
                    new UpdateSamplePoolRequest
                    {
                        PoolName = values.Text(Name), PoolDescription = values.Text(Description),
                        PooledOnlySamples = Samples(values, PooledOnly), PooledAndIndependentSamples = Samples(values, Independent),
                        IsReference = values.IsOn(Reference),
                    },
                    running),
            token),
    };

    private static string? ProblemWith(FormValues values, int sampleCount)
    {
        foreach (var key in new[] { PooledOnly, Independent })
        {
            if (!SampleIndexes.TryRead(values.Text(key), sampleCount, out _))
            {
                return $"Enter sample numbers from 1 to {sampleCount}, for example 1-3, 5.";
            }
        }

        var pooledOnly = Samples(values, PooledOnly);
        var independent = Samples(values, Independent);
        return pooledOnly.Count + independent.Count == 0 ? "Enter the samples in this pool."
            : pooledOnly.Intersect(independent).Any() ? "A sample can't be in both lists."
            : null;
    }

    private static IReadOnlyList<int> Samples(FormValues values, string key) =>
        SampleIndexes.TryRead(values.Text(key), int.MaxValue, out var samples) ? samples : [];

    private static string SampleRanges(IEnumerable<int>? samples) => samples is null ? "" : SampleIndexes.Write(samples);

    private async Task<EditResult> SaveAsync(long tableId, Func<SyncConnection, CancellationToken, Task> send, CancellationToken cancellationToken)
    {
        await source.OnServerAsync(
            async (connection, services, running) =>
            {
                await send(connection, running).ConfigureAwait(false);
                await services.Columns.RefreshTableAsync(tableId, null, running).ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(false);
        return new EditResult { Refreshes = true };
    }

    private Task<CachedMetadataTable> ReadTableAsync(long tableId, CancellationToken cancellationToken) => source.ReadAsync(
        async (context, _) =>
        {
            var table = await MetadataForms.RequireTableAsync(context, tableId, cancellationToken).ConfigureAwait(false);
            return table is { CanEdit: true, IsLocked: false } ? table : throw new SyncException("You can't edit this table.");
        },
        cancellationToken);

    private Task<CachedSamplePool> ReadPoolAsync(long poolId, CancellationToken cancellationToken) => source.ReadAsync(
        async (context, _) => await context.SamplePools.FirstOrDefaultAsync(row => row.ServerId == poolId, cancellationToken).ConfigureAwait(false)
            ?? throw new SyncException(RowQueries.MissingRow),
        cancellationToken);
}

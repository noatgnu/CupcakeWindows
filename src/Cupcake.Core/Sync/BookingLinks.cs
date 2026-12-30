using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Sync;

internal sealed class BookingLinks(SyncConnection connection, InstrumentSync instruments)
{
    private const string Booking = "booking";

    public async Task LinkSessionAsync(Guid sessionClientId, CancellationToken cancellationToken)
    {
        var notes = await connection.ReadAsync(context => context.StepAnnotations
            .Where(row => row.SessionClientId == sessionClientId
                && row.AnnotationType == Booking && row.ServerId != null && row.InstrumentUsageServerId == null)
            .Select(row => row.ServerId!.Value)
            .ToListAsync(cancellationToken)).ConfigureAwait(false);
        await LinkAsync<InstrumentUsageStepAnnotationDto>(
            notes,
            "instrument-usage-step-annotations/",
            "step_annotation",
            dto => dto.InstrumentUsage,
            async (context, note, usage) =>
            {
                foreach (var row in await context.StepAnnotations.Where(row => row.ServerId == note).ToListAsync(cancellationToken).ConfigureAwait(false))
                {
                    row.InstrumentUsageServerId = usage;
                }
            },
            cancellationToken).ConfigureAwait(false);
    }

    public async Task LinkJobAsync(Guid jobClientId, CancellationToken cancellationToken)
    {
        var notes = await connection.ReadAsync(context => context.InstrumentJobAnnotations
            .Where(row => row.InstrumentJobClientId == jobClientId && row.AnnotationType == Booking && row.InstrumentUsageServerId == null)
            .Select(row => row.ServerId)
            .ToListAsync(cancellationToken)).ConfigureAwait(false);
        await LinkAsync<InstrumentUsageJobAnnotationDto>(
            notes,
            "instrument-usage-job-annotations/",
            "instrument_job_annotation",
            dto => dto.InstrumentUsage,
            async (context, note, usage) =>
            {
                if (await context.InstrumentJobAnnotations.FindAsync([note], cancellationToken).ConfigureAwait(false) is { } row)
                {
                    row.InstrumentUsageServerId = usage;
                }
            },
            cancellationToken).ConfigureAwait(false);
    }

    private async Task LinkAsync<TLink>(
        IReadOnlyList<long> notes,
        string path,
        string filter,
        Func<TLink, long> usageId,
        Func<NotebookContext, long, long, Task> link,
        CancellationToken cancellationToken)
    {
        foreach (var note in notes)
        {
            try
            {
                var page = await connection.Client.GetAsync<PaginatedResponse<TLink>>(
                    path, [SyncConnection.Filter(filter, note)], cancellationToken: cancellationToken).ConfigureAwait(false);
                if (page.Results.Count == 0)
                {
                    continue;
                }

                var usage = await connection.GetAsync<InstrumentUsageDto>(
                    $"instrument-usage/{usageId(page.Results[0])}/", cancellationToken).ConfigureAwait(false);
                await connection.SaveAsync(
                    async context =>
                    {
                        await instruments.StoreUsageAsync(context, usage, cancellationToken).ConfigureAwait(false);
                        await link(context, note, usage.Id).ConfigureAwait(false);
                    },
                    cancellationToken).ConfigureAwait(false);
            }
            catch (ApiException exception) when (exception is not ApiTransportException)
            {
            }
        }
    }
}

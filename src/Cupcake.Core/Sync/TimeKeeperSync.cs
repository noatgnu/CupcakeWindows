using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Sync;

internal sealed class TimeKeeperSync(SyncConnection connection)
{
    public async Task RefreshAsync(Guid sessionClientId, long sessionServerId, CancellationToken cancellationToken)
    {
        var timers = await connection.GetAllAsync<TimeKeeperDto>("time-keepers/", "session", sessionServerId, cancellationToken)
            .ConfigureAwait(false);
        await connection.SaveAsync(context => StoreAsync(context, sessionClientId, timers, cancellationToken), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task SendActionAsync(Guid clientId, TimeKeeperAction action, CancellationToken cancellationToken)
    {
        using var context = connection.Notebook.CreateContext();
        var row = await context.RequireAsync<CachedTimeKeeper>(clientId, cancellationToken).ConfigureAwait(false);
        var serverId = row.ServerId;
        if (serverId is null)
        {
            var created = await connection.PostAsync<CreateTimeKeeperRequest, TimeKeeperDto>(
                "time-keepers/",
                new CreateTimeKeeperRequest
                {
                    Session = await context.RequireServerIdAsync<CachedSession>(row.SessionClientId, cancellationToken).ConfigureAwait(false),
                    Step = row.StepClientId is { } step
                        ? await context.RequireServerIdAsync<CachedProtocolStep>(step, cancellationToken).ConfigureAwait(false)
                        : null,
                    CurrentDuration = row.CurrentDuration,
                    OriginalDuration = row.OriginalDuration,
                },
                cancellationToken).ConfigureAwait(false);
            await connection.LinkAsync<CachedTimeKeeper>(clientId, created.Id, _ => { }, cancellationToken).ConfigureAwait(false);
            serverId = created.Id;
        }

        var path = action switch
        {
            TimeKeeperAction.Start => "start_timer",
            TimeKeeperAction.Stop => "stop_timer",
            TimeKeeperAction.Reset => "reset",
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, null),
        };
        var response = await connection.PostAsync<object, TimeKeeperActionResponse>(
            $"time-keepers/{serverId}/{path}/", new { }, cancellationToken).ConfigureAwait(false);
        await connection.LinkAsync<CachedTimeKeeper>(
            clientId,
            response.TimeKeeper.Id,
            linked => Apply(linked, response.TimeKeeper),
            cancellationToken).ConfigureAwait(false);
    }

    private static async Task StoreAsync(
        NotebookContext context, Guid sessionClientId, IReadOnlyList<TimeKeeperDto> timers, CancellationToken cancellationToken)
    {
        var steps = await context.ClientIdsAsync<CachedProtocolStep>(timers.Select(dto => dto.Step).OfType<long>(), cancellationToken)
            .ConfigureAwait(false);
        var queued = await context.QueuedClientIdsAsync(OutboxOperationType.SyncTimeKeeperAction, cancellationToken).ConfigureAwait(false);
        var rows = await context.TimeKeepers.Where(row => row.SessionClientId == sessionClientId).ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var dto in timers.Where(dto => dto.Step is not { } step || steps.ContainsKey(step)))
        {
            Guid? step = dto.Step is { } id ? steps[id] : null;
            var row = rows.Find(row => row.ServerId == dto.Id) ?? rows.Find(row => row.ServerId is null && row.StepClientId == step);
            if (row is null)
            {
                row = new CachedTimeKeeper
                {
                    SessionClientId = sessionClientId,
                    StepClientId = step,
                    CurrentDuration = dto.CurrentDuration,
                    OriginalDuration = dto.OriginalDuration,
                };
                context.Add(row);
                rows.Add(row);
            }

            row.ServerId = dto.Id;
            if (!queued.Contains(row.ClientId))
            {
                Apply(row, dto);
            }
        }

        await context.RecordAuthorsAsync(
            RecordAuthorKind.TimeKeeper, timers, dto => (dto.Id, dto.User, dto.UserUsername), cancellationToken).ConfigureAwait(false);
    }

    private static void Apply(CachedTimeKeeper row, TimeKeeperDto dto)
    {
        row.Started = dto.Started;
        row.StartTime = dto.StartTime;
        row.CurrentDuration = dto.CurrentDuration;
        row.OriginalDuration = dto.OriginalDuration;
    }
}

using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks.Entities;

namespace Cupcake.Core.Sync;

internal sealed class TimeKeeperSync(SyncConnection connection)
{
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
            linked =>
            {
                linked.Started = response.TimeKeeper.Started;
                linked.StartTime = response.TimeKeeper.StartTime;
                linked.CurrentDuration = response.TimeKeeper.CurrentDuration;
                linked.OriginalDuration = response.TimeKeeper.OriginalDuration;
            },
            cancellationToken).ConfigureAwait(false);
    }
}

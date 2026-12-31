using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Networking;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Browsing;

public sealed record RunningTimer(Guid ClientId, RecordLink Session, string Label, DateTimeOffset FinishesAt);

public static class RunningTimers
{
    public static async Task<IReadOnlyList<RunningTimer>> ListAsync(BrowseSource source, CancellationToken cancellationToken = default)
    {
        var (rows, reagents) = await source.ReadAsync(
            async (context, _) =>
            {
                var timers = await (
                    from timer in context.TimeKeepers
                    where timer.Started && timer.StartTime != null
                    join session in context.Sessions on timer.SessionClientId equals session.ClientId
                    join step in context.ProtocolSteps on timer.StepClientId equals step.ClientId
                    select new { timer, session.Name, step.ClientId, step.StepDescription }).ToListAsync(cancellationToken).ConfigureAwait(false);
                var steps = timers.Select(row => row.ClientId).ToList();
                var uses = await (
                    from use in context.StepReagents
                    where steps.Contains(use.StepClientId)
                    join reagent in context.Reagents on use.ReagentClientId equals reagent.ClientId
                    select new { use, reagent }).ToListAsync(cancellationToken).ConfigureAwait(false);
                return (timers, uses.ToLookup(row => row.use.StepClientId, row => new StepReagentUse(row.use, row.reagent)));
            },
            cancellationToken).ConfigureAwait(false);
        return
        [
            .. rows
                .Where(row => ApiDate.Parse(row.timer.StartTime) is not null)
                .Select(row => new RunningTimer(
                    row.timer.ClientId,
                    new RecordLink.Session(row.timer.SessionClientId),
                    $"{(string.IsNullOrWhiteSpace(row.Name) ? "Untitled Session" : row.Name)}: {StepText.Render(row.StepDescription, [.. reagents[row.ClientId]]).SingleLine}",
                    ApiDate.Parse(row.timer.StartTime)!.Value.AddSeconds(row.timer.CurrentDuration)))
                .OrderBy(timer => timer.FinishesAt),
        ];
    }
}

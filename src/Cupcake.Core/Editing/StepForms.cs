using Cupcake.Core.Browsing;
using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Editing;

internal sealed class StepForms(BrowseSource source)
{
    private const string Description = "description";
    private const string Duration = "duration";

    public EditForm ChangeTimer(RecordEdit.ChangeTimer edit) => new()
    {
        Title = edit.Action == TimeKeeperAction.Reset ? "Reset Timer?" : $"{edit.Action} Timer",
        Message = edit.Action == TimeKeeperAction.Reset ? "The timer stops and goes back to its full time." : "",
        SubmitLabel = edit.Action.ToString(),
        RunsAtOnce = edit.Action != TimeKeeperAction.Reset,
        IsDestructive = edit.Action == TimeKeeperAction.Reset,
        Submit = async (_, token) =>
        {
            await source.WriteAsync(context => ChangeAsync(context, edit, token), token).ConfigureAwait(false);
            return new EditResult();
        },
    };

    public EditForm MarkDone(RecordEdit.MarkDone edit) => new()
    {
        Title = edit.IsDone ? "Mark Done" : "Mark Not Done",
        SubmitLabel = edit.IsDone ? "Mark Done" : "Mark Not Done",
        RunsAtOnce = true,
        Submit = async (_, token) =>
        {
            await source.WriteAsync(
                async context =>
                {
                    var session = await context.RequireAsync<CachedSession>(edit.SessionClientId, token).ConfigureAwait(false);
                    session.LastViewedStepClientId = edit.StepClientId;
                    var mark = await context.CompletedItems.FindAsync([edit.SessionClientId, edit.ItemClientId], token).ConfigureAwait(false);
                    if (edit.IsDone && mark is null)
                    {
                        context.Add(new CompletedItem { SessionClientId = edit.SessionClientId, ItemClientId = edit.ItemClientId });
                    }
                    else if (!edit.IsDone && mark is not null)
                    {
                        context.Remove(mark);
                    }
                },
                token).ConfigureAwait(false);
            return new EditResult();
        },
    };

    public EditForm AddVariation(RecordEdit.AddVariation edit) => new()
    {
        Title = "Add Variation",
        SubmitLabel = "Save",
        Fields =
        [
            new TextField(Description, "Description") { IsRequired = true, IsMultiline = true },
            new DurationField(Duration, "Duration") { IsRequired = true },
        ],
        Submit = async (values, token) =>
        {
            await source.OnServerAsync(
                async (connection, services, running) =>
                {
                    var (session, step) = await connection.ReadAsync(async context => (
                        await context.RequireServerIdAsync<CachedSession>(edit.SessionClientId, running).ConfigureAwait(false),
                        await context.RequireServerIdAsync<CachedProtocolStep>(edit.StepClientId, running).ConfigureAwait(false)))
                        .ConfigureAwait(false);
                    var dto = await connection.PostAsync<CreateStepVariationRequest, StepVariationDto>(
                        "step-variations/",
                        new CreateStepVariationRequest
                        {
                            Step = step,
                            Session = session,
                            VariationDescription = values.Text(Description),
                            VariationDuration = values.Seconds(Duration),
                        },
                        running).ConfigureAwait(false);
                    await connection.SaveAsync(context => SessionSync.StoreVariationsAsync(context, [dto], running), running).ConfigureAwait(false);
                },
                token).ConfigureAwait(false);
            return new EditResult();
        },
    };

    public EditForm DeleteVariation(long serverId) => new()
    {
        Title = "Delete Variation?",
        Message = "This can't be undone.",
        SubmitLabel = "Delete",
        IsDestructive = true,
        Submit = async (_, token) =>
        {
            await source.OnServerAsync(
                async (connection, _, running) =>
                {
                    await connection.DeleteAsync($"step-variations/{serverId}/", running).ConfigureAwait(false);
                    await connection.SaveAsync(
                        async context => context.RemoveRange(await context.StepVariations
                            .Where(row => row.ServerId == serverId).ToListAsync(running).ConfigureAwait(false)),
                        running).ConfigureAwait(false);
                },
                token).ConfigureAwait(false);
            return new EditResult();
        },
    };

    private async Task ChangeAsync(NotebookContext context, RecordEdit.ChangeTimer edit, CancellationToken cancellationToken)
    {
        var now = source.Clock.GetUtcNow();
        var session = await context.RequireAsync<CachedSession>(edit.SessionClientId, cancellationToken).ConfigureAwait(false);
        session.LastViewedStepClientId = edit.StepClientId;
        var timer = await context.TimeKeepers
            .FirstOrDefaultAsync(row => row.SessionClientId == edit.SessionClientId && row.StepClientId == edit.StepClientId, cancellationToken)
            .ConfigureAwait(false);
        if (timer is null)
        {
            if (edit.Action != TimeKeeperAction.Start)
            {
                return;
            }

            var step = await context.RequireAsync<CachedProtocolStep>(edit.StepClientId, cancellationToken).ConfigureAwait(false);
            var duration = step.StepDuration ?? throw new SyncException("This step has no duration to time.");
            timer = new CachedTimeKeeper
            {
                SessionClientId = edit.SessionClientId, StepClientId = edit.StepClientId, CurrentDuration = duration, OriginalDuration = duration,
            };
            context.Add(timer);
        }

        if (edit.Action == TimeKeeperAction.Start)
        {
            if (timer.Started)
            {
                return;
            }

            timer.StartTime = ApiDate.Format(now);
        }
        else
        {
            timer.CurrentDuration = edit.Action == TimeKeeperAction.Reset ? timer.OriginalDuration : StepTimer.From(timer).RemainingAt(now);
            timer.StartTime = null;
        }

        timer.Started = edit.Action == TimeKeeperAction.Start;
        if (source.Sync is not null)
        {
            await context.EnqueueAsync(new TimeKeeperActionPayload(edit.Action), timer.ClientId, cancellationToken).ConfigureAwait(false);
        }
    }
}

using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Sync;

namespace Cupcake.Core.Browsing.Records;

internal sealed class TaskList(BrowseSource source)
{
    private readonly Lock changing = new();
    private readonly List<LiveEvent.TaskChanged> missed = [];
    private PaginatedResponse<AsyncTaskDto>? page;
    private int loading;

    public bool IsLoaded => page is not null;

    public int Count => page?.Count ?? 0;

    public IReadOnlyList<AsyncTaskDto> Rows => page?.Results ?? [];

    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        if (source.Sync is not { } sync)
        {
            return;
        }

        lock (changing)
        {
            loading++;
        }

        PaginatedResponse<AsyncTaskDto>? loaded = null;
        try
        {
            loaded = await sync.Records.TasksAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            lock (changing)
            {
                page = loaded is null ? page : missed.Aggregate(loaded, (current, change) => Updated(current, change) ?? current);
                if (--loading == 0)
                {
                    missed.Clear();
                }
            }
        }
    }

    public async Task<bool> FollowAsync(LiveEvent change, CancellationToken cancellationToken)
    {
        if (change is LiveEvent.TaskChanged task)
        {
            lock (changing)
            {
                if (loading > 0)
                {
                    missed.Add(task);
                }

                if (page is not null && Updated(page, task) is { } updated)
                {
                    page = updated;
                    return true;
                }
            }
        }
        else if (change is not LiveEvent.Connected)
        {
            return false;
        }

        await LoadAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    private static PaginatedResponse<AsyncTaskDto>? Updated(PaginatedResponse<AsyncTaskDto> page, LiveEvent.TaskChanged change)
    {
        if (page.Results.FirstOrDefault(row => row.Id == change.TaskId) is not { } known)
        {
            return null;
        }

        if (known.IsTerminal && change.Status is "QUEUED" or "STARTED")
        {
            return page;
        }

        var updated = known with
        {
            TaskType = change.TaskType ?? known.TaskType,
            Status = change.Status,
            ProgressPercentage = change.Progress ?? known.ProgressPercentage,
            ProgressDescription = change.Description ?? known.ProgressDescription,
            ErrorMessage = change.Error ?? known.ErrorMessage,
        };
        return page with { Results = [.. page.Results.Select(row => row == known ? updated : row)] };
    }
}

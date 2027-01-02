using System.Globalization;
using Cupcake.Core.Editing;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Sync;

namespace Cupcake.Core.Browsing.Records;

internal sealed class ServerTasksPage(BrowseSource source) : NotebookPage(source)
{
    internal const string Validation = "VALIDATE_TABLE";
    private const string Status = "status";
    private static readonly RowList<string> Statuses = ["All", "Queued", "Started", "Success", "Failure", "Cancelled"];
    private readonly TaskList tasks = new(source);

    public override IReadOnlyList<LiveTopic> Topics => [LiveTopic.Notifications];

    public override Task RefreshAsync(DetailChoices choices, bool includesNotes, CancellationToken cancellationToken = default) =>
        tasks.LoadAsync(cancellationToken);

    public override Task<bool> FollowAsync(LiveEvent change, CancellationToken cancellationToken = default) =>
        tasks.FollowAsync(change, cancellationToken);

    private protected override Task<DetailPage?> ReadAsync(
        NotebookContext context, Viewer viewer, DetailChoices choices, CancellationToken cancellationToken)
    {
        var chosen = choices.Get(Status);
        var all = tasks.Rows;
        var shown = all.Where(task => chosen == 0 || task.Status.Equals(Statuses[chosen], StringComparison.OrdinalIgnoreCase));
        return Task.FromResult<DetailPage?>(new DetailPage(
            !tasks.IsLoaded ? "Async Tasks" : $"Async Tasks ({tasks.Count.ToString(CultureInfo.InvariantCulture)})",
            [
                new DetailSection("Tasks", [.. shown.Select(Entry)])
                {
                    EmptyMessage = tasks.IsLoaded ? "No tasks found." : "Tasks are shown when Cupcake can reach the server.",
                },
            ])
        {
            Choices = [new DetailChoice(Status, "Status", Statuses, chosen)],
            Edits = all.Any(task => task.IsTerminal)
                ? [new EditOption("Clear Completed", new RecordEdit.ClearServerTasks()) { IsPrimary = true }]
                : [],
        });
    }

    private static BadgeTone ToneOf(string status) => status switch
    {
        "SUCCESS" => BadgeTone.Good,
        "FAILURE" => BadgeTone.Critical,
        "CANCELLED" => BadgeTone.Neutral,
        _ => BadgeTone.Caution,
    };

    private static string Progress(AsyncTaskDto task) => string.Create(
        CultureInfo.InvariantCulture,
        $"{task.ProgressPercentage:0}%{(task.ProgressDescription.Length > 0 ? $" · {task.ProgressDescription}" : "")}");

    private EntryItem Entry(AsyncTaskDto task) => new(task.TaskTypeDisplay is { Length: > 0 } label ? label : task.TaskType, task.MetadataTableName ?? "")
    {
        Text = string.Join('\n', new[]
        {
            Source.Moments.Relative(task.CreatedAt),
            !task.IsTerminal ? Progress(task) : "",
            task.Status == "FAILURE" ? task.ErrorMessage : "",
        }.Where(text => text.Length > 0)),
        Badges = [new Badge(Statuses.FirstOrDefault(status => status.Equals(task.Status, StringComparison.OrdinalIgnoreCase)) ?? task.Status, ToneOf(task.Status))],
        Edits =
        [
            .. task.Status == "SUCCESS" && task.TaskType == Validation
                ? [new EditOption("View Report", new RecordEdit.OpenValidationReport(task.Id)) { IsPrimary = true }]
                : task.Status == "SUCCESS" && task.TaskType is "EXPORT_PROTOCOLS_IO" or "EXPORT_RUN_PROTOCOLS_IO"
                    ? [new EditOption("View Result", new RecordEdit.OpenProtocolsIoResult(task.Id)) { IsPrimary = true }]
                : task.Status == "SUCCESS" && task.TaskType.StartsWith("EXPORT", StringComparison.Ordinal)
                    ? [new EditOption("Download", new RecordEdit.DownloadTaskFile(task.Id)) { IsPrimary = true }]
                    : Array.Empty<EditOption>(),
            .. task.Status == "FAILURE" && Source.Sync?.Records.Tasks.CanRetry(task.Id) == true
                ? [new EditOption("Retry", new RecordEdit.RetryServerTask(task.Id)) { IsPrimary = true }]
                : Array.Empty<EditOption>(),
            new EditOption(task.IsTerminal ? "Delete" : "Cancel", new RecordEdit.RemoveServerTask(task.Id, task.IsTerminal)) { IsDestructive = true },
        ],
    };
}

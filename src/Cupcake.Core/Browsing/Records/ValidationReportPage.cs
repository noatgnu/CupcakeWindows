using System.Globalization;
using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Editing;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Networking.Metadata;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Sync;

namespace Cupcake.Core.Browsing.Records;

internal sealed class ValidationReportPage(BrowseSource source, string taskId, RecordEdit? again) : NotebookPage(source)
{
    private TableValidationTaskDto? task;

    public override IReadOnlyList<LiveTopic> Topics => [LiveTopic.Notifications];

    public override async Task RefreshAsync(DetailChoices choices, bool includesNotes, CancellationToken cancellationToken = default)
    {
        if (Source.Sync is { } sync && task is not { IsFinished: true })
        {
            task = await sync.Records.TaskAsync(taskId, cancellationToken).ConfigureAwait(false);
        }
    }

    public override async Task<bool> FollowAsync(LiveEvent change, CancellationToken cancellationToken = default)
    {
        var isMine = change is LiveEvent.TaskChanged { TaskId: var id } && id == taskId;
        if (task is { IsFinished: true } || (!isMine && change is not LiveEvent.Connected))
        {
            return false;
        }

        if (task is not null && change is LiveEvent.TaskChanged { Status: "QUEUED" or "STARTED" } moved)
        {
            task = task with
            {
                Status = moved.Status,
                ProgressPercentage = moved.Progress ?? task.ProgressPercentage,
                ProgressDescription = moved.Description ?? task.ProgressDescription,
            };
            return true;
        }

        await RefreshAsync([], includesNotes: false, cancellationToken).ConfigureAwait(false);
        return true;
    }

    private protected override Task<DetailPage?> ReadAsync(
        NotebookContext context, Viewer viewer, DetailChoices choices, CancellationToken cancellationToken)
    {
        var isFinished = task is { IsFinished: true };
        var report = isFinished && task!.Status == "SUCCESS" ? TableValidationReport.From(task.Result) : null;
        return Task.FromResult<DetailPage?>(new DetailPage(
            "Validate SDRF",
            report is not null ? [.. Report(report)] : [new DetailSection(isFinished ? "Validation Failed" : "Progress", [.. isFinished ? Failure() : Progress()])])
        {
            Badges = report is null ? [] : [report.Success ? new Badge("Passed", BadgeTone.Good) : new Badge("Needs attention", BadgeTone.Critical)],
            Edits = report is not null && again is not null ? [new EditOption("Validate Again", again) { IsPrimary = true }] : [],
        });
    }

    private static IEnumerable<DetailSection> Report(TableValidationReport report)
    {
        yield return new DetailSection("Result", [
            .. report.TableName is { Length: > 0 } name ? [new FieldItem("Table", name)] : Array.Empty<DetailItem>(),
            new FieldItem("Schemas passed", $"{Number(report.PassedSchemas)} of {Number(report.TotalSchemas)}"),
            new FieldItem("Errors", Number(report.ErrorCount), report.ErrorCount > 0 ? BadgeTone.Critical : BadgeTone.Good),
            new FieldItem("Warnings", Number(report.WarningCount), report.WarningCount > 0 ? BadgeTone.Caution : BadgeTone.Good),
        ]);
        if (report.GeneralErrors.Count + report.GeneralWarnings.Count > 0)
        {
            yield return new DetailSection("General", [.. Issues(report.GeneralErrors, report.GeneralWarnings)]);
        }

        foreach (var schema in report.Schemas)
        {
            var result = schema.Success ? "Passed" : schema.Errors.Count == 1 ? "1 error" : $"{Number(schema.Errors.Count)} errors";
            yield return new DetailSection($"{schema.SchemaName} · {result}", [.. Issues(schema.Errors, schema.Warnings)])
            {
                EmptyMessage = "No problems found.",
            };
        }
    }

    private static IEnumerable<EntryItem> Issues(IEnumerable<ValidationIssue> errors, IEnumerable<ValidationIssue> warnings) =>
        errors.Select(issue => Entry(issue, new Badge("Error", BadgeTone.Critical)))
            .Concat(warnings.Select(issue => Entry(issue, new Badge("Warning", BadgeTone.Caution))));

    private static EntryItem Entry(ValidationIssue issue, Badge badge) => new(issue.Location ?? "Table", issue.Value is { } value ? $"Value: {value}" : "")
    {
        Text = issue.Suggestion is { Length: > 0 } suggestion ? $"{issue.Message}\nSuggestion: {suggestion}" : issue.Message,
        Badges = [badge],
    };

    private static string Number(int value) => value.ToString(CultureInfo.CurrentCulture);

    private IEnumerable<DetailItem> Progress()
    {
        yield return new ProgressItem(
            Math.Clamp(task?.ProgressPercentage ?? 0, 0, 100),
            task is null ? "Waiting for the server" : task.ProgressDescription is { Length: > 0 } description ? description : "Validating…");
        yield return new TextItem(new RichText([new RichParagraph([new RichRun("You can close this. The report stays in Async Tasks.")])]));
    }

    private IEnumerable<DetailItem> Failure() =>
        [new NoticeItem(task?.ErrorMessage is { Length: > 0 } message ? message : "The validation did not finish.", BadgeTone.Critical)];
}

using System.Globalization;
using Cupcake.Core.Browsing;
using Cupcake.Core.Metadata.Documents;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Editing;

internal sealed class SdrfAttachForm(SdrfLibrary library, Guid documentId)
{
    private const string Target = "target";
    private const string NewJob = "new";
    private const string ExistingJob = "existing";
    private const string Name = "name";
    private const string Type = "type";
    private const string Job = "job";

    public async Task<EditForm> OpenAsync(CancellationToken cancellationToken)
    {
        if (library.Account is not { Sync: { } sync } source)
        {
            return new EditForm
            {
                Title = "Attach to Job",
                SubmitLabel = "Attach",
                RunsAtOnce = true,
                Submit = (_, _) => Task.FromResult(new EditResult
                {
                    Report = new EditReport(
                        "Sign In Required", "Sign in to a Cupcake server first, then open this local SDRF file to attach it to a job."),
                }),
            };
        }

        var document = library.Documents.Require(documentId);
        var jobs = await source.ReadAsync(
            (context, _) => context.InstrumentJobs.OrderByDescending(job => job.CreatedAt).ToListAsync(cancellationToken), cancellationToken)
            .ConfigureAwait(false);
        Guid? created = null;
        return new EditForm
        {
            Title = "Attach to Job",
            Destination = string.Create(
                CultureInfo.InvariantCulture, $"{document.FileName} · Samples: {document.SampleCount} · Columns: {document.Columns.Count}"),
            SubmitLabel = "Attach",
            Fields =
            [
                new ChoiceField(Target, "Attach to", [new FormOption(NewJob, "A new job"), new FormOption(ExistingJob, "An existing job")], NewJob)
                {
                    IsRequired = true,
                },
                new TextField(Name, "Job name") { ShownWhen = Target, ShownFor = [NewJob] },
                new ChoiceField(Type, "Type", JobForms.Types, JobForms.Types[0].Id) { ShownWhen = Target, ShownFor = [NewJob] },
                new ChoiceField(
                    Job,
                    "Existing Jobs",
                    [.. jobs.Select(job => new FormOption(job.ClientId.ToString(), Labels.JobName(job.JobName)) { Detail = StateOf(job) })])
                {
                    ShownWhen = Target, ShownFor = [ExistingJob], EmptyMessage = "There are no jobs on this computer.",
                },
            ],
            Check = values => values.Choice(Target) == NewJob
                ? values.Text(Name).Length > 0 ? null : "Job name is needed."
                : values.Choice(Job) is null ? "Choose a job." : null,
            Submit = async (values, token) =>
            {
                var jobId = values.Choice(Target) == NewJob
                    ? created ??= await CreateJobAsync(source, values, token).ConfigureAwait(false)
                    : Guid.Parse(values.Choice(Job)!);
                if (values.Choice(Target) == ExistingJob && values.ConfirmedTopic != values.Choice(Job)
                    && await ReplacedByAsync(source, jobId, token).ConfigureAwait(false) is { } question)
                {
                    throw new ConfirmationNeededException(question, "Replace Table", values.Choice(Job)!);
                }

                await new SdrfAttachments(library.Documents, sync).AttachAsync(documentId, jobId, token).ConfigureAwait(false);
                return new EditResult { SendsChanges = true };
            },
        };
    }

    private static async Task<Guid> CreateJobAsync(BrowseSource source, FormValues values, CancellationToken cancellationToken)
    {
        var job = new CachedInstrumentJob
        {
            JobName = values.Text(Name), JobType = values.Choice(Type)!, CreatedAt = source.Clock.GetUtcNow(),
        };
        await source.WriteAsync(
            async context =>
            {
                context.Add(job);
                await source.SendLaterAsync(context, OutboxOperationType.CreateInstrumentJob, job.ClientId, cancellationToken).ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(false);
        return job.ClientId;
    }

    private static bool HasValue(CachedMetadataColumn column) => column.NotApplicable || column.NotAvailable
        || !string.IsNullOrWhiteSpace(column.Value) || column.Modifiers.Any(modifier => !string.IsNullOrWhiteSpace(modifier.Value));

    private bool HasOtherWaiting(Guid jobClientId) =>
        library.Documents.WaitingFor(jobClientId) is { } waiting && waiting.Id != documentId;

    private string StateOf(CachedInstrumentJob job) =>
        HasOtherWaiting(job.ClientId) ? "Another SDRF file is waiting to attach"
        : job.MetadataTableServerId is not null ? "Has metadata table"
        : job.ServerId is null ? "Offline draft"
        : "No metadata table yet";

    private Task<string?> ReplacedByAsync(BrowseSource source, Guid jobClientId, CancellationToken cancellationToken) => source.ReadAsync(
        async (context, _) =>
        {
            var job = await context.InstrumentJobs.FirstAsync(row => row.ClientId == jobClientId, cancellationToken).ConfigureAwait(false);
            var columns = job.MetadataTableServerId is { } table
                ? await context.MetadataColumns.Where(row => row.MetadataTableServerId == table).ToListAsync(cancellationToken).ConfigureAwait(false)
                : null;
            if (!HasOtherWaiting(jobClientId) && (columns is null || (columns.Count > 0 && !columns.Any(HasValue))))
            {
                return null;
            }

            var document = library.Documents.Require(documentId);
            var staffOnly = (columns ?? []).Where(column => column.StaffOnly).Select(column => column.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var skipped = document.Columns
                .Where(column => staffOnly.Contains(column.Name) && HasValue(column.AsMetadataColumn()))
                .Select(column => column.Name)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            var question = $"\"{Labels.JobName(job.JobName)}\" already has a metadata table. Attaching \"{document.FileName}\" replaces its submitter columns and sample rows. Staff-only columns and their values are kept.";
            return skipped.Count == 0
                ? question
                : $"{question} Values in {string.Join(", ", skipped)} will not be uploaded because those columns are staff-only on this job.";
        },
        cancellationToken);
}

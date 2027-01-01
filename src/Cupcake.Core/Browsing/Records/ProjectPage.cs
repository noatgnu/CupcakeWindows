using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Editing;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Browsing.Records;

internal sealed class ProjectPage(BrowseSource source, Guid clientId) : NotebookPage(source)
{
    private protected override async Task<DetailPage?> ReadAsync(
        NotebookContext context, Viewer viewer, DetailChoices choices, CancellationToken cancellationToken)
    {
        if (await context.Projects.FirstOrDefaultAsync(row => row.ClientId == clientId, cancellationToken).ConfigureAwait(false) is not { } project)
        {
            return null;
        }

        var terms = await context.TranscriptionTerms
            .Where(row => row.Scope == TranscriptionTermScope.Project
                && !row.PendingDeletion
                && (row.ProjectClientId == clientId || (row.ProjectServerId != null && row.ProjectServerId == project.ServerId)))
            .OrderBy(row => row.Text)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var jobs = await context.InstrumentJobs
            .Where(row => row.ProjectClientId == clientId)
            .OrderByDescending(row => row.CreatedAt)
            .Select(row => new { row.ClientId, row.JobName, row.Status })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var description = HtmlReader.Read(project.ProjectDescription);
        return new DetailPage(
            project.ProjectName,
            [
                new DetailSection("Description", description.IsEmpty ? [] : [new TextItem(description)]) { EmptyMessage = "No description." },
                new DetailSection("Jobs", [
                    .. jobs.Select(job => new LinkItem(Labels.JobName(job.JobName), new RecordLink.Job(job.ClientId))
                    {
                        Detail = Labels.Status(job.Status),
                    }),
                ]) { EmptyMessage = "No jobs in this project." },
                new DetailSection("Dictation Terms", [
                    .. terms.Select(term => new FieldItem(term.Text, term.SpokenForm.Length > 0 ? $"Said as \u201C{term.SpokenForm}\u201D" : "")),
                ]) { EmptyMessage = "No dictation terms." },
            ])
        {
            Edits = project.MissingSince is not null ? [] :
            [
                new EditOption("Edit Project", new RecordEdit.EditProject(clientId)) { IsPrimary = true },
                new EditOption("Delete Project", new RecordEdit.DeleteProject(clientId)) { IsDestructive = true },
            ],
            Badges = [.. Source.SyncState(project.ServerId), .. Badge.For(project)],
        };
    }
}

using Cupcake.Core.Browsing;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;

namespace Cupcake.Core.Editing;

internal sealed class ProjectForms(BrowseSource source)
{
    private const string Name = "name";
    private const string Description = "description";

    public EditForm New() => new()
    {
        Title = "New Project",
        SubmitLabel = "Create",
        Fields = Fields("", ""),
        Submit = async (values, token) =>
        {
            var project = new CachedProject
            {
                ProjectName = values.Text(Name),
                ProjectDescription = values.Text(Description) is { Length: > 0 } text ? text : null,
                CreatedAt = source.Clock.GetUtcNow(),
            };
            await source.WriteAsync(
                async context =>
                {
                    context.Add(project);
                    await source.SendLaterAsync(context, OutboxOperationType.CreateProject, project.ClientId, token).ConfigureAwait(false);
                },
                token).ConfigureAwait(false);
            return new EditResult(new RecordLink.Project(project.ClientId));
        },
    };

    public async Task<EditForm> EditAsync(Guid clientId, CancellationToken cancellationToken)
    {
        var project = await RequireAsync(clientId, cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Edit Project",
            SubmitLabel = "Save",
            Fields = Fields(project.ProjectName, project.ProjectDescription ?? ""),
            Submit = async (values, token) =>
            {
                await source.ChangeAsync<CachedProject>(
                    clientId,
                    row =>
                    {
                        row.ProjectName = values.Text(Name);
                        row.ProjectDescription = values.Text(Description);
                        row.UpdatedAt = source.Clock.GetUtcNow();
                    },
                    async (connection, services, running) =>
                    {
                        var id = await connection.ReadAsync(context => context.RequireServerIdAsync<CachedProject>(clientId, running)).ConfigureAwait(false);
                        await services.Projects.UpdateAsync(
                            id,
                            new UpdateProjectRequest { ProjectName = values.Text(Name), ProjectDescription = values.Text(Description) },
                            running).ConfigureAwait(false);
                    },
                    token).ConfigureAwait(false);
                return new EditResult();
            },
        };
    }

    public async Task<EditForm> DeleteAsync(Guid clientId, CancellationToken cancellationToken)
    {
        var project = await RequireAsync(clientId, cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Delete Project?",
            Message = $"\"{project.ProjectName}\" and its dictation terms will be deleted. Its jobs are kept without a project. This can't be undone.",
            SubmitLabel = "Delete",
            IsDestructive = true,
            Submit = async (_, token) =>
            {
                await source.RemoveAsync<CachedProject>(
                    clientId, "projects", context => LocalRemoval.ProjectAsync(context, clientId, token), token).ConfigureAwait(false);
                return new EditResult(ClosesRecord: true);
            },
        };
    }

    private static RowList<FormField> Fields(string name, string description) =>
    [
        new TextField(Name, "Project name", name) { IsRequired = true },
        new TextField(Description, "Description (optional)", description) { IsMultiline = true },
    ];

    private Task<CachedProject> RequireAsync(Guid clientId, CancellationToken cancellationToken) =>
        source.ReadAsync((context, _) => context.RequireAsync<CachedProject>(clientId, cancellationToken), cancellationToken);
}

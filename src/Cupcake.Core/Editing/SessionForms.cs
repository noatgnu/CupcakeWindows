using System.Globalization;
using Cupcake.Core.Browsing;
using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Editing;

internal sealed class SessionForms(BrowseSource source)
{
    private const string Name = "name";
    private const string Public = "public";
    private const string Projects = "projects";
    private const string Protocols = "protocols";

    public async Task<EditForm> NewAsync(Guid? protocol, CancellationToken cancellationToken)
    {
        var (protocols, projects) = await source.ReadAsync(
            async (context, _) => (
                await context.Protocols
                    .Where(row => row.MissingSince == null)
                    .OrderByDescending(row => row.CreatedAt)
                    .Select(row => new { row.ClientId, row.ProtocolTitle })
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false),
                await ProjectsAsync(context, cancellationToken).ConfigureAwait(false)),
            cancellationToken).ConfigureAwait(false);
        var title = protocols.Find(row => row.ClientId == protocol)?.ProtocolTitle;
        return new EditForm
        {
            Title = "New Session",
            SubmitLabel = protocol is null ? "Create" : "Start",
            Fields =
            [
                new TextField(Name, "Session name", title is null ? "" : $"{title}, {source.Moments.Absolute(source.Clock.GetUtcNow())}")
                {
                    IsRequired = true,
                },
                new SwitchField(Public, "Public", true),
                ProjectsField(projects, []),
                .. protocol is null
                    ? new FormField[]
                    {
                        new ChecklistField(
                            Protocols,
                            "Protocols (optional)",
                            [.. protocols.Select(row => new FormOption(row.ClientId.ToString(), row.ProtocolTitle))],
                            [])
                        {
                            EmptyMessage = "No protocols on this computer.",
                        },
                    }
                    : [],
            ],
            Submit = async (values, token) =>
            {
                List<Guid> chosen = protocol is { } only ? [only] : [.. values.Chosen(Protocols).Select(Guid.Parse)];
                var session = new CachedSession
                {
                    Name = values.Text(Name),
                    Enabled = values.IsOn(Public),
                    IsRunning = true,
                    Status = "running",
                    ProjectServerIds = values.Chosen(Projects) is { Count: > 0 } picked ? ServerIds(picked) : null,
                    ProtocolClientIds = chosen,
                    CreatedAt = source.Clock.GetUtcNow(),
                };
                await source.WriteAsync(
                    async context =>
                    {
                        context.Add(session);
                        await source.SendLaterAsync(context, OutboxOperationType.CreateSession, session.ClientId, token).ConfigureAwait(false);
                    },
                    token).ConfigureAwait(false);
                return new EditResult(new RecordLink.Session(session.ClientId));
            },
        };
    }

    public async Task<EditForm> EditAsync(Guid clientId, CancellationToken cancellationToken)
    {
        var (session, projects) = await source.ReadAsync(
            async (context, _) => (
                await context.RequireAsync<CachedSession>(clientId, cancellationToken).ConfigureAwait(false),
                await ProjectsAsync(context, cancellationToken).ConfigureAwait(false)),
            cancellationToken).ConfigureAwait(false);
        projects =
        [
            .. projects,
            .. (session.ProjectServerIds ?? [])
                .Select(id => id.ToString(CultureInfo.InvariantCulture))
                .Except(projects.Select(option => option.Id))
                .Select(id => new FormOption(id, "A project that isn't on this computer")),
        ];
        RowList<string> selected = [.. (session.ProjectServerIds ?? []).Select(id => id.ToString(CultureInfo.InvariantCulture))];
        return new EditForm
        {
            Title = "Edit Session",
            SubmitLabel = "Save",
            Fields =
            [
                new TextField(Name, "Session name", session.Name ?? "") { IsRequired = true },
                new SwitchField(Public, "Public", session.Enabled),
                ProjectsField(projects, selected),
            ],
            Submit = async (values, token) =>
            {
                var chosen = values.Chosen(Projects);
                var changed = chosen.ToHashSet().SetEquals(selected) ? null : ServerIds(chosen);
                await source.ChangeAsync<CachedSession>(
                    clientId,
                    row =>
                    {
                        row.Name = values.Text(Name);
                        row.Enabled = values.IsOn(Public);
                        row.ProjectServerIds = changed ?? row.ProjectServerIds;
                    },
                    (_, services, running) => services.Sessions.UpdateAsync(
                        clientId,
                        new UpdateSessionRequest { Name = values.Text(Name), Enabled = values.IsOn(Public), Projects = changed },
                        running),
                    token).ConfigureAwait(false);
                return new EditResult();
            },
        };
    }

    public async Task<EditForm> DeleteAsync(Guid clientId, CancellationToken cancellationToken)
    {
        var session = await source.ReadAsync(
            (context, _) => context.RequireAsync<CachedSession>(clientId, cancellationToken), cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Delete Session?",
            Message = $"\"{HtmlReader.SingleLine(session.Name)}\" and its notes will be deleted. This can't be undone.",
            SubmitLabel = "Delete",
            IsDestructive = true,
            Submit = async (_, token) =>
            {
                await source.RemoveAsync<CachedSession>(
                    clientId, "sessions", context => LocalRemoval.SessionAsync(context, clientId, token), token).ConfigureAwait(false);
                return new EditResult(ClosesRecord: true);
            },
        };
    }

    private static ChecklistField ProjectsField(RowList<FormOption> projects, RowList<string> selected) =>
        new(Projects, "Projects", projects, selected) { EmptyMessage = "No synced projects available." };

    private static List<long> ServerIds(RowList<string> ids) =>
        [.. ids.Select(id => long.Parse(id, CultureInfo.InvariantCulture)).Order()];

    private static async Task<RowList<FormOption>> ProjectsAsync(NotebookContext context, CancellationToken cancellationToken)
    {
        var rows = await context.Projects
            .Where(row => row.MissingSince == null && row.ServerId != null)
            .OrderBy(row => row.ProjectName)
            .Select(row => new { row.ServerId, row.ProjectName })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return [.. rows.Select(row => new FormOption(row.ServerId!.Value.ToString(CultureInfo.InvariantCulture), row.ProjectName))];
    }
}

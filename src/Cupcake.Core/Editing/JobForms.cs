using System.Globalization;
using Cupcake.Core.Browsing;
using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Editing;

internal sealed class JobForms(BrowseSource source)
{
    private const string Name = "name";
    private const string Type = "type";
    private const string Project = "project";
    private const string Samples = "samples";
    private const string Engine = "engine";
    private const string EngineVersion = "version";
    private const string Method = "method";
    private const string Location = "location";
    private const string Funder = "funder";
    private const string CostCenter = "costCenter";
    private const string Group = "group";
    private const string Staff = "staff";

    internal static RowList<FormOption> Types { get; } =
        [.. new[] { "analysis", "maintenance", "other" }.Select(type => new FormOption(type, Labels.Status(type)))];

    public async Task<EditForm> NewAsync(CancellationToken cancellationToken) => new()
    {
        Title = "New Job",
        SubmitLabel = "Create",
        Fields =
        [
            new TextField(Name, "Job name") { IsRequired = true },
            new ChoiceField(Type, "Type", Types, "analysis")
            {
                IsRequired = true,
            },
            new ChoiceField(Project, "Project", await ProjectsAsync(needsServer: false, cancellationToken).ConfigureAwait(false), ""),
        ],
        Submit = async (values, token) =>
        {
            var job = new CachedInstrumentJob
            {
                JobName = values.Text(Name),
                JobType = values.Choice(Type)!,
                ProjectClientId = ChosenProject(values),
                CreatedAt = source.Clock.GetUtcNow(),
            };
            await source.WriteAsync(
                async context =>
                {
                    context.Add(job);
                    await source.SendLaterAsync(context, OutboxOperationType.CreateInstrumentJob, job.ClientId, token).ConfigureAwait(false);
                },
                token).ConfigureAwait(false);
            return new EditResult(new RecordLink.Job(job.ClientId));
        },
    };

    public async Task<EditForm> DetailsAsync(Guid clientId, CancellationToken cancellationToken)
    {
        var details = await GetAsync<InstrumentJobDetailsDto>(clientId, cancellationToken).ConfigureAwait(false);
        if (!details.CanEdit)
        {
            throw new SyncException("You can't edit this job.");
        }

        var known = await SuggestionsAsync(cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Edit Job Details",
            SubmitLabel = "Save",
            Fields =
            [
                new TextField(Name, "Job name", details.JobName ?? "") { IsRequired = true },
                new NumberField(Samples, "Number of samples", details.SampleNumber) { IsRequired = true },
                new TextField(Engine, "Search engine (optional)", details.SearchEngine ?? "") { Suggestions = [.. known.SearchEngineNames] },
                new TextField(EngineVersion, "Search engine version (optional)", details.SearchEngineVersion ?? "")
                {
                    Suggestions = [.. known.SearchEngines.Values.SelectMany(versions => versions).Distinct()],
                },
                new TextField(Method, "Method (optional)", details.Method ?? ""),
                new TextField(Location, "Location (optional)", details.Location ?? ""),
            ],
            Check = values => values.Number(Samples) is >= 1 and <= int.MaxValue and var count && double.IsInteger(count)
                ? null
                : "The number of samples has to be a whole number of 1 or more.",
            Submit = async (values, token) =>
            {
                await PatchAsync(
                    clientId,
                    new UpdateInstrumentJobDetailsRequest
                    {
                        JobName = values.Text(Name),
                        SampleNumber = (int)values.Number(Samples)!.Value,
                        SearchEngine = Optional(values, Engine),
                        SearchEngineVersion = Optional(values, EngineVersion),
                        Method = Optional(values, Method),
                        Location = Optional(values, Location),
                    },
                    token).ConfigureAwait(false);
                return new EditResult();
            },
        };
    }

    public async Task<EditForm> ProjectAsync(Guid clientId, CancellationToken cancellationToken)
    {
        var job = await RequireAsync(clientId, cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Change Project",
            Destination = Labels.JobName(job.JobName),
            SubmitLabel = "Save",
            Fields =
            [
                new ChoiceField(
                    Project,
                    "Project",
                    await ProjectsAsync(job.ServerId is not null, cancellationToken).ConfigureAwait(false),
                    job.ProjectClientId?.ToString() ?? ""),
            ],
            Submit = async (values, token) =>
            {
                var project = ChosenProject(values);
                await source.ChangeAsync<CachedInstrumentJob>(
                    clientId,
                    row => row.ProjectClientId = project,
                    async (connection, services, running) =>
                    {
                        var (jobId, projectId) = await connection.ReadAsync(async context => (
                            await context.RequireServerIdAsync<CachedInstrumentJob>(clientId, running).ConfigureAwait(false),
                            project is { } chosen
                                ? await context.RequireServerIdAsync<CachedProject>(chosen, running).ConfigureAwait(false)
                                : (long?)null)).ConfigureAwait(false);
                        await services.Jobs.PatchAsync(jobId, new UpdateInstrumentJobProjectRequest { Project = projectId }, running)
                            .ConfigureAwait(false);
                    },
                    token).ConfigureAwait(false);
                return new EditResult();
            },
        };
    }

    public async Task<EditForm> FundingAsync(Guid clientId, CancellationToken cancellationToken)
    {
        var job = await RequireAsync(clientId, cancellationToken).ConfigureAwait(false);
        var known = await SuggestionsAsync(cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Edit Funding",
            Destination = Labels.JobName(job.JobName),
            SubmitLabel = "Save",
            Fields =
            [
                new TextField(Funder, "Funder", job.Funder ?? "") { Suggestions = [.. known.Funders] },
                new TextField(CostCenter, "Cost center", job.CostCenter ?? "") { Suggestions = [.. known.CostCenters] },
            ],
            Submit = async (values, token) =>
            {
                await PatchAsync(
                    clientId,
                    new UpdateInstrumentJobFunderCostCenterRequest { Funder = Optional(values, Funder), CostCenter = Optional(values, CostCenter) },
                    token).ConfigureAwait(false);
                return new EditResult();
            },
        };
    }

    public async Task<EditForm> LabGroupAsync(Guid clientId, CancellationToken cancellationToken)
    {
        var (job, groups) = await source.ReadAsync(
            async (context, _) => (
                await context.RequireAsync<CachedInstrumentJob>(clientId, cancellationToken).ConfigureAwait(false),
                await context.LabGroups.Where(row => row.AllowProcessJobs).OrderBy(row => row.Name).ToListAsync(cancellationToken).ConfigureAwait(false)),
            cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Change Lab Group",
            Destination = Labels.JobName(job.JobName),
            SubmitLabel = "Save",
            Fields =
            [
                new ChoiceField(
                    Group,
                    "Lab group",
                    [.. groups.Select(row => new FormOption(row.ServerId.ToString(CultureInfo.InvariantCulture), row.Name))],
                    job.LabGroupServerId?.ToString(CultureInfo.InvariantCulture))
                {
                    IsRequired = true, EmptyMessage = "None of your lab groups process jobs.",
                },
            ],
            Submit = async (values, token) =>
            {
                await PatchAsync(
                    clientId,
                    new UpdateInstrumentJobLabGroupRequest { LabGroup = long.Parse(values.Choice(Group)!, CultureInfo.InvariantCulture) },
                    token).ConfigureAwait(false);
                return new EditResult();
            },
        };
    }

    public async Task<EditForm> StaffAsync(Guid clientId, CancellationToken cancellationToken)
    {
        var job = await RequireAsync(clientId, cancellationToken).ConfigureAwait(false);
        var group = job.LabGroupServerId ?? throw new SyncException("Choose a lab group for this job first.");
        IReadOnlyList<UserDto> members = [];
        await source.OnServerAsync(
            async (connection, _, running) => members = await connection.Client.GetAllAsync<UserDto>(
                $"lab-groups/{group}/members/", [new("direct_only", "true")], cancellationToken: running).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
        var managesPermissions = await source.ReadAsync(
            async (context, viewer) => viewer.IsStaff
                || await context.LabGroups.AnyAsync(row => row.ServerId == group && row.CanManage, cancellationToken).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
        var assigned = job.StaffServerIds.Zip(job.StaffUsernames, (id, name) => (Id: id, Name: name))
            .Where(person => members.All(member => member.Id != person.Id));
        return new EditForm
        {
            Title = "Assign Staff",
            Destination = Labels.JobName(job.JobName),
            SubmitLabel = "Save",
            Fields =
            [
                new ChecklistField(
                    Staff,
                    "Lab group members",
                    [
                        .. members.Select(member => new FormOption(member.Id.ToString(CultureInfo.InvariantCulture), member.Username)),
                        .. assigned.Select(person => new FormOption(
                            person.Id.ToString(CultureInfo.InvariantCulture), $"{person.Name} (not in this lab group)")),
                    ],
                    LabGroupOptions.Ids(job.StaffServerIds))
                {
                    EmptyMessage = "This lab group has no direct members.",
                },
                .. managesPermissions
                    ? [new LinkField("permissions", "Manage Permissions…", new RecordLink.LabGroupPermissions(group))]
                    : Array.Empty<FormField>(),
            ],
            Submit = async (values, token) =>
            {
                await PatchAsync(clientId, new UpdateInstrumentJobStaffRequest { Staff = LabGroupOptions.ServerIds(values.Chosen(Staff)) }, token)
                    .ConfigureAwait(false);
                return new EditResult();
            },
        };
    }

    public EditForm Submit(Guid clientId) => new()
    {
        Title = "Submit Job?",
        Message = "The lab group and staff running the job can see it once it's submitted. After that, only they can change its details.",
        SubmitLabel = "Submit",
        Submit = (_, token) => ActAsync(clientId, "submit", token),
    };

    public EditForm Cancel(Guid clientId) => new()
    {
        Title = "Cancel Job?",
        Message = "A cancelled job can't be started again.",
        SubmitLabel = "Cancel Job",
        DismissLabel = "Keep Job",
        IsDestructive = true,
        Submit = (_, token) => ActAsync(clientId, "cancel", token),
    };

    private static string? Optional(FormValues values, string key) => values.Text(key) is { Length: > 0 } text ? text : null;

    private static Guid? ChosenProject(FormValues values) => Guid.TryParse(values.Choice(Project), out var project) ? project : null;

    private Task<RowList<FormOption>> ProjectsAsync(bool needsServer, CancellationToken cancellationToken) => source.ReadAsync<RowList<FormOption>>(
        async (context, _) =>
        [
            new FormOption("", "None"),
            .. (await context.Projects
                .Where(row => row.MissingSince == null && (!needsServer || row.ServerId != null))
                .OrderBy(row => row.ProjectName)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false)).Select(row => new FormOption(row.ClientId.ToString(), row.ProjectName)),
        ],
        cancellationToken);

    private async Task<JobAutocompleteFields> SuggestionsAsync(CancellationToken cancellationToken)
    {
        var known = new JobAutocompleteFields();
        try
        {
            await source.OnServerAsync(
                async (connection, _, running) =>
                    known = await connection.GetAsync<JobAutocompleteFields>("instrument-jobs/autocomplete_fields/", running).ConfigureAwait(false),
                cancellationToken).ConfigureAwait(false);
        }
        catch (ApiException)
        {
        }

        return known;
    }

    private async Task<TDto> GetAsync<TDto>(Guid clientId, CancellationToken cancellationToken)
    {
        TDto? found = default;
        await source.OnServerAsync(
            async (connection, _, running) =>
            {
                var id = await connection.ReadAsync(context => context.RequireServerIdAsync<CachedInstrumentJob>(clientId, running)).ConfigureAwait(false);
                found = await connection.GetAsync<TDto>($"instrument-jobs/{id}/", running).ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(false);
        return found!;
    }

    private Task PatchAsync<TBody>(Guid clientId, TBody body, CancellationToken cancellationToken) => source.OnServerAsync(
        async (connection, services, running) =>
        {
            var id = await connection.ReadAsync(context => context.RequireServerIdAsync<CachedInstrumentJob>(clientId, running)).ConfigureAwait(false);
            await services.Jobs.PatchAsync(id, body, running).ConfigureAwait(false);
        },
        cancellationToken);

    private async Task<EditResult> ActAsync(Guid clientId, string action, CancellationToken cancellationToken)
    {
        await source.OnServerAsync(
            async (connection, services, running) =>
            {
                var id = await connection.ReadAsync(context => context.RequireServerIdAsync<CachedInstrumentJob>(clientId, running)).ConfigureAwait(false);
                await services.Jobs.ActAsync(id, action, running).ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(false);
        return new EditResult();
    }

    private Task<CachedInstrumentJob> RequireAsync(Guid clientId, CancellationToken cancellationToken) =>
        source.ReadAsync((context, _) => context.RequireAsync<CachedInstrumentJob>(clientId, cancellationToken), cancellationToken);
}

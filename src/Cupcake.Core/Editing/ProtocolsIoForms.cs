using System.Globalization;
using Cupcake.Core.Browsing;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;

namespace Cupcake.Core.Editing;

internal sealed class ProtocolsIoForms(BrowseSource source)
{
    public const string Account = "protocols-io/account/";

    public const string WhyConnect =
        "Connect your protocols.io account to import protocols, export Cupcake protocols and sessions, "
        + "and search protocols.io reagents and units from metadata columns.";

    private const string Title = "Export to protocols.io";
    private const string Token = "token";
    private const string Target = "target";
    private const string Scale = "scale";
    private const string Protocols = "protocols";
    private const string NewRuns = "newRuns";
    private const string Page = "page";
    private static readonly EditReport Queued = new("Export Queued", "Check Async Tasks in Jobs for progress and the result.");

    public EditForm Connect(Func<CancellationToken, Task<EditForm>>? next = null) => new()
    {
        Title = "Connect protocols.io",
        Message = next is null ? WhyConnect : "Connect your protocols.io account first. The access token is kept on your Cupcake server.",
        SubmitLabel = "Connect",
        Fields = [new TextField(Token, "Access token") { IsRequired = true, IsSecret = true }],
        Submit = async (values, token) =>
        {
            await source.OnServerAsync(
                (connection, _, running) => connection.PostAsync<ProtocolsIoConnectRequest, ProtocolsIoAccountStatusDto>(
                    Account, new ProtocolsIoConnectRequest { AccessToken = values.Text(Token) }, running),
                token).ConfigureAwait(false);
            return new EditResult { Refreshes = true, Next = next is null ? null : await next(token).ConfigureAwait(false) };
        },
    };

    public EditForm Disconnect() => new()
    {
        Title = "Disconnect protocols.io?",
        Message = "Your access token is removed from the Cupcake server. Protocols and runs already on protocols.io stay there.",
        SubmitLabel = "Disconnect",
        IsDestructive = true,
        Submit = async (_, token) =>
        {
            await source.OnServerAsync(
                (connection, _, running) => connection.DeleteAsync($"{Account}disconnect/", running), token).ConfigureAwait(false);
            return new EditResult { Refreshes = true };
        },
    };

    public Task<EditForm> ProtocolAsync(Guid clientId, CancellationToken cancellationToken) =>
        WhenConnectedAsync(token => OpenProtocolAsync(clientId, token), cancellationToken);

    public Task<EditForm> SessionAsync(Guid clientId, CancellationToken cancellationToken) =>
        WhenConnectedAsync(token => OpenSessionAsync(clientId, token), cancellationToken);

    public async Task<EditForm> ResultAsync(string taskId, CancellationToken cancellationToken)
    {
        ProtocolsIoExportTaskDto? task = null;
        await source.OnServerAsync(
            async (connection, _, running) =>
                task = await connection.GetAsync<ProtocolsIoExportTaskDto>($"async-tasks/{taskId}/", running).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
        var result = task?.Result ?? throw new SyncException("The server has no result for this export.");
        RowList<FormOption> pages = result.ProtocolUrl is { Length: > 0 } address
            ? [new FormOption(address, address)]
            : [.. result.Runs.Select(run => new FormOption(run.RecordUrl, run.Title) { Detail = Changes(run) })];
        var summary = result.ProtocolUrl is null
            ? ""
            : $"{Count(result.StepsSaved, "step")} saved.{(result.StepsDeleted.Count > 0 ? $" {Count(result.StepsDeleted.Count, "other step")} deleted." : "")}";
        return new EditForm
        {
            Title = "Exported to protocols.io",
            Message = string.Join('\n', new[] { summary }.Concat(result.Warnings).Concat(result.Runs.SelectMany(run => run.Warnings)).Where(line => line.Length > 0)),
            SubmitLabel = "Open in Browser",
            DismissLabel = "Close",
            Fields = [new ChoiceField(Page, "Page", pages, pages.FirstOrDefault()?.Id) { IsRequired = true, EmptyMessage = "The server sent no link." }],
            Submit = (values, _) => Task.FromResult(new EditResult
            {
                OpensPage = Uri.TryCreate(values.Choice(Page), UriKind.Absolute, out var page) && page.Scheme is "http" or "https"
                    ? page
                    : throw new SyncException("The server sent a link that Cupcake can't open."),
            }),
        };
    }

    private async Task<EditForm> WhenConnectedAsync(Func<CancellationToken, Task<EditForm>> open, CancellationToken cancellationToken)
    {
        var isConnected = false;
        await source.OnServerAsync(
            async (connection, _, running) =>
                isConnected = (await connection.GetAsync<ProtocolsIoAccountStatusDto>(Account, running).ConfigureAwait(false)).Connected,
            cancellationToken).ConfigureAwait(false);
        return isConnected ? await open(cancellationToken).ConfigureAwait(false) : Connect(open);
    }

    private async Task<EditForm> OpenProtocolAsync(Guid clientId, CancellationToken cancellationToken)
    {
        var path = await PathAsync<CachedProtocol>("protocols", clientId, cancellationToken).ConfigureAwait(false);
        List<ProtocolsIoExportDto> exports = [];
        await source.OnServerAsync(
            async (connection, _, running) =>
                exports = await connection.GetAsync<List<ProtocolsIoExportDto>>($"{path}exports/", running).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
        var earlier = new FormPreview("Previous exports", [.. exports.Select(Line)]);
        return new EditForm
        {
            Title = Title,
            Message = "Choose an existing protocols.io protocol to write into. Its title, description, materials and steps are replaced, "
                + "and any steps that aren't from this protocol are deleted.",
            SubmitLabel = "Export",
            Fields =
            [
                new TextField(Target, "Address, URI or GUID")
                {
                    IsRequired = true,
                    Suggestions = [.. exports.Where(export => export.Session is null).Select(export => export.ProtocolsIoUrl).Distinct()],
                },
                new NumberField(Scale, "Scaling factor", 1) { IsRequired = true },
            ],
            Preview = exports.Count > 0 ? _ => earlier : null,
            Check = values => values.Number(Scale) > 0 ? null : "Enter a scaling factor above zero.",
            Submit = (values, token) => QueueAsync(
                $"{path}export/",
                new ProtocolsIoExportProtocolRequest { Target = values.Text(Target), ScalingFactor = values.Number(Scale)!.Value },
                token),
        };
    }

    private async Task<EditForm> OpenSessionAsync(Guid clientId, CancellationToken cancellationToken)
    {
        var path = await PathAsync<CachedSession>("sessions", clientId, cancellationToken).ConfigureAwait(false);
        List<ProtocolsIoSessionExportStatusEntryDto> entries = [];
        await source.OnServerAsync(
            async (connection, _, running) =>
                entries = await connection.GetAsync<List<ProtocolsIoSessionExportStatusEntryDto>>($"{path}status/", running).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = Title,
            Message = "Each protocol you choose gets a protocols.io run with this session's notes as comments.",
            SubmitLabel = "Export",
            Fields =
            [
                new ChecklistField(
                    Protocols,
                    "Protocols",
                    [.. entries.Select(entry => new FormOption(Text(entry.ProtocolId), entry.ProtocolTitle) { Detail = Describe(entry) })],
                    [.. entries.Where(entry => entry.ProtocolExport is not null || entry.Run is not null).Select(entry => Text(entry.ProtocolId))])
                {
                    IsRequired = true, EmptyMessage = "This session has no protocols to export.",
                },
                new SwitchField(NewRuns, "Create new runs instead of updating earlier ones", false),
            ],
            Submit = (values, token) => QueueAsync(
                $"{path}export/",
                new ProtocolsIoExportSessionRequest
                {
                    Protocols = [.. values.Chosen(Protocols).Select(id => long.Parse(id, CultureInfo.InvariantCulture))],
                    NewRuns = values.IsOn(NewRuns),
                },
                token),
        };
    }

    private async Task<EditResult> QueueAsync<TRequest>(string path, TRequest request, CancellationToken cancellationToken)
    {
        await source.OnServerAsync(
            (_, services, running) => services.Tasks.StartAsync(
                async (connection, token) =>
                    (await connection.PostAsync<TRequest, ProtocolsIoExportQueuedResponse>(path, request, token).ConfigureAwait(false)).TaskId,
                running),
            cancellationToken).ConfigureAwait(false);
        return new EditResult { Report = Queued };
    }

    private async Task<string> PathAsync<TRow>(string kind, Guid clientId, CancellationToken cancellationToken)
        where TRow : class, IServerLinked
    {
        var id = await source.ReadAsync(
            (context, _) => context.RequireServerIdAsync<TRow>(clientId, cancellationToken), cancellationToken).ConfigureAwait(false);
        return $"protocols-io/{kind}/{Text(id)}/";
    }

    private PreviewLine Line(ProtocolsIoExportDto export) => new(
        export.ProtocolsIoUrl,
        string.Join(" · ", new[] { source.Moments.Relative(export.ExportedAt), export.ExportedByUsername ?? "" }.Where(text => text.Length > 0)),
        export.Session is null ? "" : "Copy made for a session",
        BadgeTone.Neutral);

    private static string Describe(ProtocolsIoSessionExportStatusEntryDto entry)
    {
        var varied = entry.VariedSteps > 0 ? $", {Count(entry.VariedSteps, "varied step")}" : "";
        return entry switch
        {
            { Run: not null, RunIsCurrent: true } => $"Already exported{varied}",
            { Run: not null } => $"Already exported, but the step variations changed since{varied}",
            { VariedSteps: > 0 } => $"No run yet{varied}. A protocols.io copy with the variations is made.",
            { ProtocolExport: not null } => "Protocol exported, no run yet",
            _ => "Export the protocol to protocols.io first",
        };
    }

    private static string Changes(ProtocolsIoRunResultDto run) => string.Join(
        ", ",
        new[] { (run.CommentsAdded, "added"), (run.CommentsUpdated, "updated"), (run.CommentsDeleted, "deleted") }
            .Where(change => change.Item1 > 0)
            .Select(change => $"{Count(change.Item1, "comment")} {change.Item2}")
            .DefaultIfEmpty("No comments changed"));

    private static string Count(int count, string noun) => string.Create(CultureInfo.CurrentCulture, $"{count} {noun}{(count == 1 ? "" : "s")}");

    private static string Text(long id) => id.ToString(CultureInfo.InvariantCulture);
}

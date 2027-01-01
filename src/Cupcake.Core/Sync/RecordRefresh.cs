using Cupcake.Core.Browsing.Records;
using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Sync;

internal delegate Task ServerEdit(SyncConnection connection, SyncServices services, CancellationToken cancellationToken);

public sealed class RecordRefresh
{
    private readonly SyncConnection connection;
    private readonly SyncServices services;
    private readonly BookingLinks bookings;
    private readonly AnnotationFolderSync folders;
    private readonly NoteFiles files;
    private readonly Lock runLock = new();
    private readonly HashSet<Task> running = [];
    private CancellationTokenSource stopping = new();

    internal RecordRefresh(SyncConnection connection, SyncServices services)
    {
        this.connection = connection;
        this.services = services;
        bookings = new BookingLinks(connection, services.Instruments);
        folders = new AnnotationFolderSync(connection);
        files = new NoteFiles(connection);
        services.Tasks.WorkFound += work => _ = RunQuietlyAsync(work);
    }

    public event Action? TimersRefreshed;

    internal ServerTaskSync Tasks => services.Tasks;

    internal Uri ServerAddress => connection.Client.BaseUrl;

    public Task SessionAsync(Guid clientId, bool includesNotes, CancellationToken cancellationToken = default) => RunAsync(
        async token =>
        {
            if (await ServerIdAsync<CachedSession>(clientId, token).ConfigureAwait(false) is not { } serverId)
            {
                return;
            }

            await TryAllAsync(
                includesNotes ? () => services.Sessions.PullAsync(token) : null,
                includesNotes ? () => services.SessionNotes.PullAsync(token) : null,
                includesNotes ? () => services.StepNotes.PullAsync(token) : null,
                async () =>
                {
                    await services.TimeKeepers.RefreshAsync(clientId, serverId, token).ConfigureAwait(false);
                    TimersRefreshed?.Invoke();
                },
                () => RefreshVariationsAsync(serverId, token),
                () => bookings.LinkSessionAsync(clientId, token)).ConfigureAwait(false);
        },
        cancellationToken);

    internal Task TimersAsync(Guid sessionClientId, CancellationToken cancellationToken) => RunAsync(
        async token =>
        {
            if (await ServerIdAsync<CachedSession>(sessionClientId, token).ConfigureAwait(false) is { } serverId)
            {
                await services.TimeKeepers.RefreshAsync(sessionClientId, serverId, token).ConfigureAwait(false);
                TimersRefreshed?.Invoke();
            }
        },
        cancellationToken);

    internal Task<IReadOnlyDictionary<long, (NoteKind Kind, long ServerId)>> SessionNotesAsync(
        long sessionServerId, CancellationToken cancellationToken) => RunAsync(
        async token =>
        {
            var written = await services.StepNotes.RefreshSessionAsync(sessionServerId, token).ConfigureAwait(false);
            var others = await services.SessionNotes.RefreshSessionAsync(sessionServerId, token).ConfigureAwait(false);
            return (IReadOnlyDictionary<long, (NoteKind, long)>)written.Select(dto => (dto.Annotation, (NoteKind.Step, dto.Id)))
                .Concat(others.Where(dto => dto.Annotation is not null).Select(dto => (dto.Annotation!.Value, (NoteKind.Session, dto.Id))))
                .DistinctBy(note => note.Item1)
                .ToDictionary(note => note.Item1, note => note.Item2);
        },
        cancellationToken);

    internal Task JobNotesAsync(Guid jobClientId, long jobServerId, CancellationToken cancellationToken) =>
        RunAsync(token => services.JobNotes.RefreshAsync(jobClientId, jobServerId, token), cancellationToken);

    public Task JobAsync(Guid clientId, CancellationToken cancellationToken = default) => RunAsync(
        async token =>
        {
            if (await ServerIdAsync<CachedInstrumentJob>(clientId, token).ConfigureAwait(false) is not { } serverId)
            {
                return;
            }

            await TryAllAsync(
                async () =>
                {
                    var job = await services.Jobs.RefreshAsync(serverId, token).ConfigureAwait(false);
                    if (job.MetadataTable is { } table)
                    {
                        await services.Columns.RefreshTableAsync(table, clientId, token).ConfigureAwait(false);
                    }
                },
                () => services.JobNotes.RefreshAsync(clientId, serverId, token),
                () => bookings.LinkJobAsync(clientId, token)).ConfigureAwait(false);
        },
        cancellationToken);

    public Task ProtocolRatingAsync(Guid clientId, CancellationToken cancellationToken = default) => RunAsync(
        async token =>
        {
            var serverId = await ServerIdAsync<CachedProtocol>(clientId, token).ConfigureAwait(false);
            var userId = await connection.ReadAsync(context => context.InstanceMetadata
                .Select(row => row.CurrentUserId)
                .FirstOrDefaultAsync(token)).ConfigureAwait(false);
            if (serverId is { } protocol && userId is { } user)
            {
                await services.Protocols.RefreshRatingAsync(protocol, user, token).ConfigureAwait(false);
            }
        },
        cancellationToken);

    public Task InstrumentAsync(long serverId, CancellationToken cancellationToken = default) => RunAsync(
        async token =>
        {
            var table = await connection.ReadAsync(context => context.Instruments
                .Where(row => row.ServerId == serverId)
                .Select(row => row.MetadataTableServerId)
                .FirstOrDefaultAsync(token)).ConfigureAwait(false);
            await TryAllAsync(
                () => services.Instruments.RefreshMaintenanceAsync(serverId, token),
                table is { } id ? () => services.Columns.RefreshTableAsync(id, null, token) : null).ConfigureAwait(false);
        },
        cancellationToken);

    public Task StoredReagentAsync(Guid clientId, CancellationToken cancellationToken = default) => RunAsync(
        async token =>
        {
            var row = await connection.ReadAsync(context => context.StoredReagents
                .AsNoTracking()
                .FirstOrDefaultAsync(row => row.ClientId == clientId, token)).ConfigureAwait(false);
            if (row?.ServerId is not { } serverId)
            {
                return;
            }

            await TryAllAsync(
                () => services.Inventory.RefreshDocumentsAsync(serverId, token),
                () => services.Inventory.RefreshSubscriptionAsync(serverId, token),
                row.MetadataTableServerId is { } table ? () => services.Columns.RefreshTableAsync(table, null, token) : null)
                .ConfigureAwait(false);
        },
        cancellationToken);

    public Task MetadataTableAsync(long serverId, CancellationToken cancellationToken = default) =>
        RunAsync(token => services.Columns.RefreshTableAsync(serverId, null, token), cancellationToken);

    internal Task<PaginatedResponse<AsyncTaskDto>> TasksAsync(CancellationToken cancellationToken) =>
        RunAsync(services.Tasks.ListAsync, cancellationToken);

    internal Task<TableValidationTaskDto> TaskAsync(string taskId, CancellationToken cancellationToken) =>
        RunAsync(token => services.Tasks.ReadAsync(taskId, token), cancellationToken);

    internal Task<ProjectColumnValuesResponse> ProjectValuesAsync(long jobServerId, string columnName, CancellationToken cancellationToken) => RunAsync(
        token => connection.Client.GetAsync<ProjectColumnValuesResponse>(
            "instrument-jobs/project_column_values/",
            [SyncConnection.Filter("job_id", jobServerId), new("column_name", columnName)],
            cancellationToken: token),
        cancellationToken);

    internal Task<IReadOnlyList<SamplePoolDto>> SamplePoolsAsync(long tableServerId, CancellationToken cancellationToken) =>
        RunAsync(token => services.Columns.RefreshPoolsAsync(tableServerId, token), cancellationToken);

    public Task SessionFoldersAsync(long sessionServerId, CancellationToken cancellationToken = default) =>
        RunAsync(token => folders.RefreshSessionAsync(sessionServerId, token), cancellationToken);

    public Task FolderAsync(long folderServerId, CancellationToken cancellationToken = default) =>
        RunAsync(token => folders.RefreshFolderAsync(folderServerId, token), cancellationToken);

    public Task FavouritesAsync(FavouriteOwner owner, string? columnName = null, CancellationToken cancellationToken = default) =>
        RunAsync(token => services.Favourites.RefreshAsync(owner, columnName, token), cancellationToken);

    public Task<IReadOnlySet<long>> ProtocolIdsAsync(ProtocolFilter filter, CancellationToken cancellationToken = default) => RunAsync(
        async token =>
        {
            var path = filter switch
            {
                ProtocolFilter.Mine => "my_protocols",
                ProtocolFilter.SharedWithMe => "shared_with_me",
                ProtocolFilter.Public => "public_protocols",
                ProtocolFilter.Vaulted => "vaulted_protocols",
                _ => throw new ArgumentOutOfRangeException(nameof(filter), filter, null),
            };
            var protocols = await connection.GetAsync<List<ProtocolDto>>($"protocols/{path}/", token).ConfigureAwait(false);
            return (IReadOnlySet<long>)protocols.Select(dto => dto.Id).ToHashSet();
        },
        cancellationToken);

    internal Task<InstrumentManagement> ManagementAsync(long instrumentServerId, CancellationToken cancellationToken) => RunAsync(
        async token =>
        {
            var detail = await connection.GetAsync<InstrumentSupportDetailDto>($"instruments/{instrumentServerId}/", token).ConfigureAwait(false);
            return new InstrumentManagement(
                detail.SupportInformation,
                await connection.GetAllAsync<InstrumentPermissionDto>("instrument-permissions/", "instrument", instrumentServerId, token)
                    .ConfigureAwait(false),
                await connection.GetAllAsync<InstrumentFileDto>("instrument-annotations/", "instrument", instrumentServerId, token)
                    .ConfigureAwait(false));
        },
        cancellationToken);

    internal Task<IReadOnlyList<MaintenanceLogAnnotationDto>> MaintenanceAttachmentsAsync(long logServerId, CancellationToken cancellationToken) =>
        RunAsync(
            token => connection.GetAllAsync<MaintenanceLogAnnotationDto>("maintenance-log-annotations/", "maintenance_log", logServerId, token),
            cancellationToken);

    public Task<string> NoteFileAsync(NoteKind kind, Guid clientId, CancellationToken cancellationToken = default) =>
        RunAsync(token => files.OpenAsync(kind, clientId, token), cancellationToken);

    internal Task EditAsync(ServerEdit edit, CancellationToken cancellationToken) =>
        RunAsync(token => edit(connection, services, token), cancellationToken);

    internal async Task StopAsync()
    {
        Task[] unfinished;
        lock (runLock)
        {
            stopping.Cancel();
            unfinished = [.. running];
        }

        await Task.WhenAll(unfinished).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }

    internal void Resume()
    {
        lock (runLock)
        {
            stopping = new CancellationTokenSource();
        }
    }

    private async Task RunQuietlyAsync(Func<CancellationToken, Task> work)
    {
        try
        {
            await RunAsync(work, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is ApiException or OperationCanceledException)
        {
        }
    }

    private static async Task TryAllAsync(params Func<Task>?[] steps)
    {
        foreach (var step in steps)
        {
            try
            {
                await (step?.Invoke() ?? Task.CompletedTask).ConfigureAwait(false);
            }
            catch (ApiTransportException)
            {
                return;
            }
            catch (ApiException)
            {
            }
        }
    }

    private Task RefreshVariationsAsync(long sessionServerId, CancellationToken cancellationToken) =>
        services.Sessions.RefreshVariationsAsync(sessionServerId, cancellationToken);

    private Task<long?> ServerIdAsync<TRow>(Guid clientId, CancellationToken cancellationToken)
        where TRow : class, IServerLinked =>
        connection.ReadAsync(context => context.ServerIdOfAsync<TRow>(clientId, cancellationToken));

    private Task RunAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken) => RunAsync(
        async token =>
        {
            await work(token).ConfigureAwait(false);
            return true;
        },
        cancellationToken);

    private async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        CancellationTokenSource linked;
        Task<T> task;
        lock (runLock)
        {
            linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, stopping.Token);
            task = Task.Run(() => work(linked.Token), linked.Token);
            running.Add(task);
        }

        try
        {
            return await task.ConfigureAwait(false);
        }
        finally
        {
            lock (runLock)
            {
                running.Remove(task);
            }

            linked.Dispose();
        }
    }
}

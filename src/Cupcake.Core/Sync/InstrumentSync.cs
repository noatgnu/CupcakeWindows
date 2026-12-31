using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;

namespace Cupcake.Core.Sync;

internal sealed class InstrumentSync(SyncConnection connection)
{
    public Task PullInstrumentsAsync(CancellationToken cancellationToken) =>
        connection.PullTrackedAsync<CachedInstrument, InstrumentDto>("instruments/", dto => dto.Id, StoreInstrumentsAsync, cancellationToken);

    public Task PullUsageAsync(CancellationToken cancellationToken) =>
        connection.PullAsync<InstrumentUsageDto>("instrument-usage/", StoreUsageAsync, cancellationToken);

    public Task StoreInstrumentAsync(InstrumentDto dto, CancellationToken cancellationToken) =>
        connection.SaveAsync(context => StoreInstrumentsAsync(context, [dto], cancellationToken), cancellationToken);

    public Task StoreUsageAsync(NotebookContext context, InstrumentUsageDto usage, CancellationToken cancellationToken) =>
        StoreUsageAsync(context, [usage], cancellationToken);

    public async Task RefreshMaintenanceAsync(long instrumentServerId, CancellationToken cancellationToken)
    {
        var logs = await connection.GetAllAsync<MaintenanceLogDto>("maintenance-logs/", "instrument", instrumentServerId, cancellationToken)
            .ConfigureAwait(false);
        await connection.SaveAsync(
            context => context.UpsertKeyedAsync(
                logs,
                dto => dto.Id,
                dto => new CachedMaintenanceLog
                {
                    ServerId = dto.Id,
                    InstrumentServerId = dto.Instrument,
                    InstrumentName = dto.InstrumentName ?? "",
                },
                (row, dto) =>
                {
                    row.InstrumentServerId = dto.Instrument;
                    row.InstrumentName = dto.InstrumentName ?? row.InstrumentName;
                    row.MaintenanceDate = dto.MaintenanceDate;
                    row.MaintenanceType = dto.MaintenanceType;
                    row.Status = dto.Status;
                    row.MaintenanceDescription = dto.MaintenanceDescription;
                    row.MaintenanceNotes = dto.MaintenanceNotes;
                    row.IsTemplate = dto.IsTemplate;
                },
                cancellationToken),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task SendUsageAsync(Guid clientId, CancellationToken cancellationToken)
    {
        using var context = connection.Notebook.CreateContext();
        var row = await context.RequireAsync<CachedInstrumentUsage>(clientId, cancellationToken).ConfigureAwait(false);
        if (row.ServerId is not null)
        {
            return;
        }

        var dto = await connection.PostAsync<CreateInstrumentUsageRequest, InstrumentUsageDto>(
            "instrument-usage/",
            new CreateInstrumentUsageRequest
            {
                Instrument = row.InstrumentServerId,
                TimeStarted = row.TimeStarted ?? throw new SyncException("This booking has no start time."),
                TimeEnded = row.TimeEnded,
                Description = row.UsageDescription,
                Maintenance = row.Maintenance,
            },
            cancellationToken).ConfigureAwait(false);
        await connection.LinkAsync<CachedInstrumentUsage>(clientId, dto.Id, linked => Apply(linked, dto), cancellationToken).ConfigureAwait(false);
    }

    private static Task StoreInstrumentsAsync(NotebookContext context, IReadOnlyList<InstrumentDto> page, CancellationToken cancellationToken) =>
        context.UpsertKeyedAsync(
            page,
            dto => dto.Id,
            dto => new CachedInstrument
            {
                ServerId = dto.Id,
                InstrumentName = dto.InstrumentName,
                Enabled = dto.Enabled,
                AcceptsBookings = dto.AcceptsBookings,
                AllowOverlappingBookings = dto.AllowOverlappingBookings,
                MaintenanceOverdue = dto.MaintenanceOverdue,
                CreatedAt = ApiDate.Parse(dto.CreatedAt) ?? DateTimeOffset.UtcNow,
            },
            Apply,
            cancellationToken);

    private static async Task StoreUsageAsync(
        NotebookContext context, IReadOnlyList<InstrumentUsageDto> page, CancellationToken cancellationToken)
    {
        await context.UpsertLinkedAsync(
            page,
            dto => dto.Id,
            dto => new CachedInstrumentUsage
            {
                InstrumentServerId = dto.Instrument,
                InstrumentName = dto.InstrumentName,
                UsageDescription = dto.Description,
                Approved = dto.Approved,
                Maintenance = dto.Maintenance,
            },
            Apply,
            cancellationToken).ConfigureAwait(false);
        await context.RecordAuthorsAsync(
            RecordAuthorKind.InstrumentUsage, page, dto => (dto.Id, dto.User, dto.UserUsername), cancellationToken).ConfigureAwait(false);
    }

    private static void Apply(CachedInstrument row, InstrumentDto dto)
    {
        row.InstrumentName = dto.InstrumentName;
        row.InstrumentDescription = dto.InstrumentDescription;
        row.Enabled = dto.Enabled;
        row.AcceptsBookings = dto.AcceptsBookings;
        row.AllowOverlappingBookings = dto.AllowOverlappingBookings;
        row.MaintenanceOverdue = dto.MaintenanceOverdue;
        row.MetadataTableServerId = dto.MetadataTableId;
        row.OwnerServerId = dto.User;
        row.IsVaulted = dto.IsVaulted;
        row.UpdatedAt = ApiDate.Parse(dto.UpdatedAt) ?? row.UpdatedAt;
        row.MissingSince = null;
    }

    private static void Apply(CachedInstrumentUsage row, InstrumentUsageDto dto)
    {
        row.InstrumentServerId = dto.Instrument;
        row.InstrumentName = dto.InstrumentName;
        row.TimeStarted = dto.TimeStarted;
        row.TimeEnded = dto.TimeEnded;
        row.UsageDescription = dto.Description;
        row.Approved = dto.Approved;
        row.Maintenance = dto.Maintenance;
    }
}

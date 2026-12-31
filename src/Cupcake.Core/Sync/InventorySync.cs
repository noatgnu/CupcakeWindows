using System.Globalization;
using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Sync;

internal sealed class InventorySync(SyncConnection connection)
{
    public Task PullStorageObjectsAsync(CancellationToken cancellationToken) =>
        connection.PullAsync<StorageObjectDto>("storage-objects/", StoreStorageObjectsAsync, cancellationToken);

    public Task PullReagentsAsync(CancellationToken cancellationToken) =>
        connection.PullTrackedAsync<CachedReagent, ReagentDto>("reagents/", dto => dto.Id, StoreReagentsAsync, cancellationToken);

    public Task PullStoredReagentsAsync(CancellationToken cancellationToken) =>
        connection.PullTrackedAsync<CachedStoredReagent, StoredReagentDto>(
            "stored-reagents/", dto => dto.Id, StoreStoredReagentsAsync, cancellationToken);

    public Task PullReagentActionsAsync(CancellationToken cancellationToken) =>
        connection.PullAsync<ReagentActionDto>("reagent-actions/", StoreReagentActionsAsync, cancellationToken);

    public Task PullStepReagentsAsync(CancellationToken cancellationToken) =>
        connection.PullAsync<StepReagentDto>("step-reagents/", StoreStepReagentsAsync, cancellationToken);

    public async Task SendStepReagentAsync(Guid clientId, CancellationToken cancellationToken)
    {
        using var context = connection.Notebook.CreateContext();
        var row = await context.RequireAsync<CachedStepReagent>(clientId, cancellationToken).ConfigureAwait(false);
        if (row.ServerId is not null)
        {
            return;
        }

        var step = await context.RequireServerIdAsync<CachedProtocolStep>(row.StepClientId, cancellationToken).ConfigureAwait(false);
        var reagent = await context.RequireAsync<CachedReagent>(row.ReagentClientId, cancellationToken).ConfigureAwait(false);
        var dto = await connection.PostAsync<CreateStepReagentRequest, StepReagentDto>(
            "step-reagents/",
            new CreateStepReagentRequest
            {
                Step = step,
                ReagentId = reagent.ServerId
                    ?? await SendReagentAsync(reagent.ClientId, reagent.Name, reagent.Unit, cancellationToken).ConfigureAwait(false),
                Quantity = row.Quantity,
                Scalable = row.Scalable,
                ScalableFactor = row.ScalableFactor,
            },
            cancellationToken).ConfigureAwait(false);
        await connection.LinkAsync<CachedStepReagent>(clientId, dto.Id, linked => Apply(linked, dto), cancellationToken).ConfigureAwait(false);
    }

    public async Task UpdateStepReagentAsync(Guid clientId, UpdateStepReagentRequest request, CancellationToken cancellationToken)
    {
        var serverId = await connection.ReadAsync(context => context.RequireServerIdAsync<CachedStepReagent>(clientId, cancellationToken))
            .ConfigureAwait(false);
        var dto = await connection.PatchAsync<UpdateStepReagentRequest, StepReagentDto>($"step-reagents/{serverId}/", request, cancellationToken)
            .ConfigureAwait(false);
        await connection.LinkAsync<CachedStepReagent>(clientId, serverId, row => Apply(row, dto), cancellationToken).ConfigureAwait(false);
    }

    public async Task SendStoredReagentAsync(Guid clientId, CancellationToken cancellationToken)
    {
        using var context = connection.Notebook.CreateContext();
        var row = await context.RequireAsync<CachedStoredReagent>(clientId, cancellationToken).ConfigureAwait(false);
        if (row.ServerId is not null)
        {
            return;
        }

        var storageObject = row.StorageObjectServerId ?? throw new ParentNotSyncedException();
        var dto = await connection.PostAsync<CreateStoredReagentRequest, StoredReagentDto>(
            "stored-reagents/",
            new CreateStoredReagentRequest
            {
                Reagent = row.ReagentServerId ?? await ReagentServerIdAsync(context, row, cancellationToken).ConfigureAwait(false),
                StorageObject = storageObject,
                Quantity = row.Quantity,
                Barcode = row.Barcode,
                ExpirationDate = row.ExpirationDate,
                LowStockThreshold = row.LowStockThreshold,
                MolecularWeight = MolecularWeight(row),
                Notes = row.Notes,
                Shareable = row.Shareable,
                AccessAll = row.AccessAll,
                NotifyOnLowStock = row.NotifyOnLowStock,
                PngBase64 = row.PngBase64,
            },
            cancellationToken).ConfigureAwait(false);
        await LinkStoredReagentAsync(clientId, dto, 0, cancellationToken).ConfigureAwait(false);
    }

    public async Task SendStoredReagentEditAsync(Guid clientId, CancellationToken cancellationToken)
    {
        using var context = connection.Notebook.CreateContext();
        var row = await context.RequireAsync<CachedStoredReagent>(clientId, cancellationToken).ConfigureAwait(false);
        var dto = await connection.PatchAsync<UpdateStoredReagentRequest, StoredReagentDto>(
            $"stored-reagents/{row.ServerId ?? throw new ParentNotSyncedException()}/",
            new UpdateStoredReagentRequest
            {
                StorageObject = row.StorageObjectServerId,
                Barcode = row.Barcode,
                ExpirationDate = row.ExpirationDate,
                LowStockThreshold = row.LowStockThreshold,
                MolecularWeight = MolecularWeight(row),
                Notes = row.Notes,
                Shareable = row.Shareable,
                AccessAll = row.AccessAll,
                AccessUsers = row.AccessUsers,
                AccessLabGroups = row.AccessLabGroups,
                NotifyOnLowStock = row.NotifyOnLowStock,
                PngBase64 = row.PngBase64,
            },
            cancellationToken).ConfigureAwait(false);
        await LinkStoredReagentAsync(clientId, dto, 1, cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteStoredReagentAsync(long serverId, CancellationToken cancellationToken)
    {
        await connection.DeleteAsync($"stored-reagents/{serverId}/", cancellationToken).ConfigureAwait(false);
        await connection.RemoveLinkedAsync<CachedStoredReagent>(serverId, cancellationToken).ConfigureAwait(false);
    }

    public async Task SendReagentActionAsync(Guid clientId, CancellationToken cancellationToken)
    {
        using var context = connection.Notebook.CreateContext();
        var row = await context.RequireAsync<CachedReagentAction>(clientId, cancellationToken).ConfigureAwait(false);
        if (row.ServerId is not null)
        {
            return;
        }

        var dto = await connection.PostAsync<CreateReagentActionRequest, ReagentActionDto>(
            "reagent-actions/",
            new CreateReagentActionRequest
            {
                Reagent = await context.RequireServerIdAsync<CachedStoredReagent>(row.StoredReagentClientId, cancellationToken).ConfigureAwait(false),
                ActionType = row.ActionType,
                Quantity = row.Quantity,
                Notes = row.Notes,
                Session = row.SessionServerId,
                Step = row.StepServerId,
                StepReagent = row.StepReagentServerId,
            },
            cancellationToken).ConfigureAwait(false);
        await connection.LinkAsync<CachedReagentAction>(clientId, dto.Id, linked => Apply(linked, dto), cancellationToken).ConfigureAwait(false);
    }

    public Task StoreLocationAsync(StorageObjectDto dto, CancellationToken cancellationToken) =>
        connection.SaveAsync(context => StoreStorageObjectsAsync(context, [dto], cancellationToken), cancellationToken);

    public async Task SubscribeAsync(CreateReagentSubscriptionRequest request, CancellationToken cancellationToken)
    {
        await RefreshSubscriptionAsync(request.StoredReagent, cancellationToken).ConfigureAwait(false);
        var existing = await connection.ReadAsync(
            context => context.ReagentSubscriptions.FirstOrDefaultAsync(row => row.StoredReagentServerId == request.StoredReagent, cancellationToken))
            .ConfigureAwait(false);
        await (existing is null
            ? connection.PostAsync<CreateReagentSubscriptionRequest, ReagentSubscriptionDto>("reagent-subscriptions/", request, cancellationToken)
            : connection.PatchAsync<UpdateReagentSubscriptionRequest, ReagentSubscriptionDto>(
                $"reagent-subscriptions/{existing.ServerId}/",
                new UpdateReagentSubscriptionRequest { NotifyOnLowStock = request.NotifyOnLowStock, NotifyOnExpiry = request.NotifyOnExpiry },
                cancellationToken)).ConfigureAwait(false);
        await RefreshSubscriptionAsync(request.StoredReagent, cancellationToken).ConfigureAwait(false);
    }

    public async Task SendStorageAccessAsync(long serverId, CancellationToken cancellationToken)
    {
        using var context = connection.Notebook.CreateContext();
        var row = await context.StorageObjects.FindAsync([serverId], cancellationToken).ConfigureAwait(false)
            ?? throw new SyncException(RowQueries.MissingRow);
        var dto = await connection.PatchAsync<UpdateStorageObjectRequest, StorageObjectDto>(
            $"storage-objects/{serverId}/",
            new UpdateStorageObjectRequest { AccessLabGroups = row.AccessLabGroups },
            cancellationToken).ConfigureAwait(false);
        await connection.SaveAsync(
            async save =>
            {
                var saved = await save.StorageObjects.FindAsync([serverId], cancellationToken).ConfigureAwait(false);
                var queued = await QueuedAccessChangesAsync(save, cancellationToken).ConfigureAwait(false);
                if (saved is not null)
                {
                    Apply(saved, dto, queued.Count(id => id == serverId) > 1);
                }
            },
            cancellationToken).ConfigureAwait(false);
    }

    public async Task RefreshDocumentsAsync(long storedReagentServerId, CancellationToken cancellationToken)
    {
        var known = await connection.ReadAsync(context => context.StoredReagentAnnotations
            .Where(row => row.StoredReagentServerId == storedReagentServerId)
            .Select(row => row.ServerId)
            .ToListAsync(cancellationToken)).ConfigureAwait(false);
        var documents = await connection.GetAllAsync<StoredReagentAnnotationDto>(
            "stored-reagent-annotations/", "stored_reagent", storedReagentServerId, cancellationToken).ConfigureAwait(false);
        var gone = known.Except(documents.Select(dto => dto.Id)).ToList();
        await connection.SaveAsync(
            async context =>
            {
                context.RemoveRange(await context.StoredReagentAnnotations
                    .Where(row => gone.Contains(row.ServerId)).ToListAsync(cancellationToken).ConfigureAwait(false));
                await context.UpsertKeyedAsync(
                    documents,
                    dto => dto.Id,
                    dto => new CachedStoredReagentAnnotation
                    {
                        ServerId = dto.Id,
                        StoredReagentServerId = dto.StoredReagent,
                        FolderServerId = dto.Folder,
                        FolderName = dto.FolderName ?? "",
                        AnnotationText = dto.AnnotationText,
                        AnnotationType = dto.AnnotationType,
                    },
                    (row, dto) =>
                    {
                        row.StoredReagentServerId = dto.StoredReagent;
                        row.FolderServerId = dto.Folder;
                        row.FolderName = dto.FolderName ?? row.FolderName;
                        row.AnnotationText = dto.AnnotationText;
                        row.AnnotationType = dto.AnnotationType;
                        row.Scratched = dto.Scratched;
                    },
                    cancellationToken).ConfigureAwait(false);
                await context.RecordAuthorsAsync(
                    RecordAuthorKind.StoredReagentAnnotation,
                    documents,
                    dto => (dto.Id, dto.AnnotationOwner, dto.AnnotationOwnerUsername),
                    cancellationToken).ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(false);
    }

    public async Task RefreshSubscriptionAsync(long storedReagentServerId, CancellationToken cancellationToken)
    {
        var user = await connection.ReadAsync(context => context.InstanceMetadata.Select(row => row.CurrentUserId).FirstOrDefaultAsync(cancellationToken))
            .ConfigureAwait(false);
        if (user is not { } userId)
        {
            return;
        }

        var page = await connection.Client.GetAsync<PaginatedResponse<ReagentSubscriptionDto>>(
            "reagent-subscriptions/",
            [SyncConnection.Filter("stored_reagent", storedReagentServerId), SyncConnection.Filter("user", userId)],
            cancellationToken: cancellationToken).ConfigureAwait(false);
        await connection.SaveAsync(
            async context =>
            {
                var row = await context.ReagentSubscriptions.FindAsync([storedReagentServerId], cancellationToken).ConfigureAwait(false);
                if (page.Results.Count == 0)
                {
                    if (row is not null)
                    {
                        context.Remove(row);
                    }

                    return;
                }

                var dto = page.Results[0];
                if (row is null)
                {
                    row = new CachedReagentSubscription
                    {
                        StoredReagentServerId = storedReagentServerId,
                        ServerId = dto.Id,
                        NotifyOnLowStock = dto.NotifyOnLowStock,
                        NotifyOnExpiry = dto.NotifyOnExpiry,
                    };
                    context.Add(row);
                }

                row.ServerId = dto.Id;
                row.NotifyOnLowStock = dto.NotifyOnLowStock;
                row.NotifyOnExpiry = dto.NotifyOnExpiry;
            },
            cancellationToken).ConfigureAwait(false);
    }

    private static string? MolecularWeight(CachedStoredReagent row) => row.MolecularWeight?.ToString("F4", CultureInfo.InvariantCulture);

    private static async Task<List<long>> QueuedAccessChangesAsync(NotebookContext context, CancellationToken cancellationToken)
    {
        var entries = await context.OutboxEntries
            .AsNoTracking()
            .Where(entry => entry.OperationType == OutboxOperationType.UpdateStorageObjectAccess)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return [.. entries.Select(entry => OutboxPayload.Read<UpdateStorageObjectAccessPayload>(entry).ServerId)];
    }

    private static async Task StoreStorageObjectsAsync(
        NotebookContext context, IReadOnlyList<StorageObjectDto> page, CancellationToken cancellationToken)
    {
        var queued = await QueuedAccessChangesAsync(context, cancellationToken).ConfigureAwait(false);
        await context.UpsertKeyedAsync(
            page,
            dto => dto.Id,
            dto => new CachedStorageObject
            {
                ServerId = dto.Id,
                ObjectType = dto.ObjectType,
                ObjectName = dto.ObjectName,
                CreatedAt = ApiDate.Parse(dto.CreatedAt) ?? DateTimeOffset.UtcNow,
            },
            (row, dto) => Apply(row, dto, queued.Contains(dto.Id)),
            cancellationToken).ConfigureAwait(false);
    }

    private static Task StoreReagentsAsync(NotebookContext context, IReadOnlyList<ReagentDto> page, CancellationToken cancellationToken) =>
        context.UpsertLinkedAsync(page, dto => dto.Id, NewReagent, Apply, cancellationToken);

    private static async Task StoreStoredReagentsAsync(
        NotebookContext context, IReadOnlyList<StoredReagentDto> page, CancellationToken cancellationToken)
    {
        var edited = await context.QueuedClientIdsAsync(OutboxOperationType.UpdateStoredReagent, cancellationToken).ConfigureAwait(false);
        await context.UpsertLinkedAsync(
            page,
            dto => dto.Id,
            dto => new CachedStoredReagent
            {
                Quantity = dto.Quantity,
                CurrentQuantity = dto.CurrentQuantity,
                CreatedAt = ApiDate.Parse(dto.CreatedAt) ?? DateTimeOffset.UtcNow,
            },
            (row, dto) => Apply(row, dto, edited.Contains(row.ClientId)),
            cancellationToken).ConfigureAwait(false);
    }

    private static async Task StoreReagentActionsAsync(
        NotebookContext context, IReadOnlyList<ReagentActionDto> page, CancellationToken cancellationToken)
    {
        var stored = await context.ClientIdsAsync<CachedStoredReagent>(page.Select(dto => dto.Reagent), cancellationToken).ConfigureAwait(false);
        var known = page.Where(dto => stored.ContainsKey(dto.Reagent)).ToList();
        await context.UpsertLinkedAsync(
            known,
            dto => dto.Id,
            dto => new CachedReagentAction
            {
                StoredReagentClientId = stored[dto.Reagent],
                ActionType = dto.ActionType,
                Quantity = dto.Quantity,
            },
            (row, dto) =>
            {
                Apply(row, dto);
                row.StoredReagentClientId = stored[dto.Reagent];
            },
            cancellationToken).ConfigureAwait(false);
        await context.RecordAuthorsAsync(
            RecordAuthorKind.ReagentAction, known, dto => (dto.Id, dto.User, dto.UserUsername), cancellationToken).ConfigureAwait(false);
    }

    private static async Task StoreStepReagentsAsync(
        NotebookContext context, IReadOnlyList<StepReagentDto> page, CancellationToken cancellationToken)
    {
        var steps = await context.ClientIdsAsync<CachedProtocolStep>(page.Select(dto => dto.Step), cancellationToken).ConfigureAwait(false);
        var known = page.Where(dto => steps.ContainsKey(dto.Step)).ToList();
        await context.UpsertLinkedAsync(
            known.Select(dto => dto.Reagent).ToList(), dto => dto.Id, NewReagent, Apply, cancellationToken).ConfigureAwait(false);
        var reagents = context.ChangeTracker.Entries<CachedReagent>().ToDictionary(entry => entry.Entity.ServerId!.Value, entry => entry.Entity.ClientId);
        await context.UpsertLinkedAsync(
            known,
            dto => dto.Id,
            dto => new CachedStepReagent
            {
                StepClientId = steps[dto.Step],
                ReagentClientId = reagents[dto.Reagent.Id],
                Quantity = dto.Quantity,
            },
            (row, dto) =>
            {
                Apply(row, dto);
                row.StepClientId = steps[dto.Step];
                row.ReagentClientId = reagents[dto.Reagent.Id];
            },
            cancellationToken).ConfigureAwait(false);
    }

    private static CachedReagent NewReagent(ReagentDto dto) => new()
    {
        Name = dto.Name,
        Unit = dto.Unit,
        CreatedAt = ApiDate.Parse(dto.CreatedAt) ?? DateTimeOffset.UtcNow,
    };

    private static void Apply(CachedReagent row, ReagentDto dto)
    {
        row.Name = dto.Name;
        row.Unit = dto.Unit;
        row.UpdatedAt = ApiDate.Parse(dto.UpdatedAt) ?? row.UpdatedAt;
        row.MissingSince = null;
    }

    private static void Apply(CachedStepReagent row, StepReagentDto dto)
    {
        row.Quantity = dto.Quantity;
        row.Scalable = dto.Scalable;
        row.ScalableFactor = dto.ScalableFactor;
    }

    private static void Apply(CachedReagentAction row, ReagentActionDto dto)
    {
        row.ActionType = dto.ActionType;
        row.Quantity = dto.Quantity;
        row.Notes = dto.Notes;
        row.SessionServerId = dto.Session;
        row.StepServerId = dto.Step;
        row.StepReagentServerId = dto.StepReagent;
    }

    private static void Apply(CachedStorageObject row, StorageObjectDto dto, bool keepAccess)
    {
        row.ObjectType = dto.ObjectType;
        row.ObjectName = dto.ObjectName;
        row.ObjectDescription = dto.ObjectDescription;
        row.StoredAtServerId = dto.StoredAt;
        row.AccessLabGroups = keepAccess || dto.AccessLabGroups is null ? row.AccessLabGroups : [.. dto.AccessLabGroups];
        row.PngBase64 = dto.PngBase64 ?? row.PngBase64;
        row.UpdatedAt = ApiDate.Parse(dto.UpdatedAt) ?? row.UpdatedAt;
    }

    private static void Apply(CachedStoredReagent row, StoredReagentDto dto, bool keepEdits)
    {
        row.ReagentServerId = dto.Reagent;
        row.ReagentName = dto.ReagentName;
        row.ReagentUnit = dto.ReagentUnit;
        row.Quantity = dto.Quantity;
        row.CurrentQuantity = dto.CurrentQuantity;
        row.MetadataTableServerId = dto.MetadataTableId;
        row.UpdatedAt = ApiDate.Parse(dto.UpdatedAt) ?? row.UpdatedAt;
        row.MissingSince = null;
        if (keepEdits)
        {
            return;
        }

        row.StorageObjectServerId = dto.StorageObject;
        row.StorageObjectName = dto.StorageObjectName;
        row.Barcode = dto.Barcode;
        row.ExpirationDate = dto.ExpirationDate;
        row.LowStockThreshold = dto.LowStockThreshold;
        row.MolecularWeight =
            double.TryParse(dto.MolecularWeight, NumberStyles.Float, CultureInfo.InvariantCulture, out var weight) ? weight : null;
        row.Notes = dto.Notes;
        row.Shareable = dto.Shareable;
        row.AccessAll = dto.AccessAll;
        row.AccessUsers = [.. dto.AccessUsers];
        row.AccessLabGroups = [.. dto.AccessLabGroups];
        row.NotifyOnLowStock = dto.NotifyOnLowStock;
        row.PngBase64 = dto.PngBase64;
    }

    private Task LinkStoredReagentAsync(Guid clientId, StoredReagentDto dto, int editsBeingSent, CancellationToken cancellationToken) =>
        connection.SaveAsync(
            async save =>
            {
                var linked = await save.RequireAsync<CachedStoredReagent>(clientId, cancellationToken).ConfigureAwait(false);
                await save.LinkAsync(linked, dto.Id, cancellationToken).ConfigureAwait(false);
                var queued = await save.OutboxEntries
                    .CountAsync(
                        entry => entry.OperationType == OutboxOperationType.UpdateStoredReagent && entry.RelatedClientId == clientId,
                        cancellationToken)
                    .ConfigureAwait(false);
                Apply(linked, dto, queued > editsBeingSent);
            },
            cancellationToken);

    private async Task<long> ReagentServerIdAsync(NotebookContext context, CachedStoredReagent row, CancellationToken cancellationToken)
    {
        if (row.ReagentClientId is not { } reagentClientId)
        {
            throw new ParentNotSyncedException();
        }

        var reagent = await context.RequireAsync<CachedReagent>(reagentClientId, cancellationToken).ConfigureAwait(false);
        return reagent.ServerId ?? await SendReagentAsync(
            reagentClientId, row.ReagentName ?? reagent.Name, row.ReagentUnit ?? reagent.Unit, cancellationToken).ConfigureAwait(false);
    }

    private async Task<long> SendReagentAsync(Guid clientId, string name, string unit, CancellationToken cancellationToken)
    {
        var dto = await connection.PostAsync<CreateReagentRequest, ReagentDto>(
            "reagents/", new CreateReagentRequest { Name = name, Unit = unit }, cancellationToken).ConfigureAwait(false);
        await connection.LinkAsync<CachedReagent>(clientId, dto.Id, linked => Apply(linked, dto), cancellationToken).ConfigureAwait(false);
        return dto.Id;
    }
}

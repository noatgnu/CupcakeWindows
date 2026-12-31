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

internal sealed class StoredReagentForms(BrowseSource source)
{
    private const string Reagent = "reagent";
    private const string Quantity = "quantity";
    private const string Location = "location";
    private const string Weight = "weight";
    private const string Barcode = "barcode";
    private const string Expires = "expires";
    private const string ExpiresOn = "expiresOn";
    private const string LowStock = "lowStock";
    private const string Notify = "notify";
    private const string NotifyExpiry = "notifyExpiry";
    private const string Notes = "notes";
    private const string Photo = "photo";
    private const string RemovePhoto = "removePhoto";
    private const string Shareable = "shareable";
    private const string Everyone = "everyone";
    private const string Groups = "groups";
    private const string Users = "users";
    private const string Action = "action";
    private const string Folder = "folder";
    private const string DayFormat = "yyyy-MM-dd";
    private static readonly string[] DocumentFolders = ["Manuals", "Certificates", "MSDS"];

    public async Task<EditForm> NewAsync(long location, CancellationToken cancellationToken)
    {
        var (known, path) = await source.ReadAsync(
            async (context, _) => (
                await ReagentNames.KnownAsync(context, cancellationToken).ConfigureAwait(false),
                (await StorageTree.LoadAsync(context, cancellationToken).ConfigureAwait(false)).PathOf(location)),
            cancellationToken).ConfigureAwait(false);
        var blank = new CachedStoredReagent { Quantity = 0, CurrentQuantity = 0 };
        return new EditForm
        {
            Title = "Add Reagent",
            Destination = path,
            SubmitLabel = "Add",
            Fields =
            [
                new ReagentField(Reagent, "Reagent", known) { IsRequired = true },
                new NumberField(Quantity, "Quantity") { IsRequired = true },
                .. DetailFields(blank),
                new SwitchField(Shareable, "Shareable", false),
                new SwitchField(Everyone, "Allow everyone to access", false) { ShownWhen = Shareable },
            ],
            Check = values => values.Reagent(Reagent).Unit.Length == 0 ? "Choose the reagent's unit."
                : values.Number(Quantity) is not > 0 ? "The quantity has to be more than zero."
                : DetailProblem(values),
            Submit = async (values, token) =>
            {
                var name = values.Reagent(Reagent);
                var stored = new CachedStoredReagent
                {
                    Quantity = values.Number(Quantity)!.Value,
                    CurrentQuantity = values.Number(Quantity)!.Value,
                    ReagentName = name.Name,
                    ReagentUnit = name.Unit,
                    StorageObjectServerId = location,
                    Shareable = values.IsOn(Shareable),
                    AccessAll = values.IsOn(Shareable) && values.IsOn(Everyone),
                    CreatedAt = source.Clock.GetUtcNow(),
                };
                Apply(stored, values);
                await source.WriteAsync(
                    async context =>
                    {
                        stored.ReagentClientId = await ReagentNames.ResolveAsync(context, name, token).ConfigureAwait(false);
                        stored.ReagentServerId = context.Reagents.Local.FirstOrDefault(row => row.ClientId == stored.ReagentClientId)?.ServerId;
                        context.Add(stored);
                        await source.SendLaterAsync(context, OutboxOperationType.CreateStoredReagent, stored.ClientId, token).ConfigureAwait(false);
                    },
                    token).ConfigureAwait(false);
                return new EditResult(new RecordLink.StoredReagent(stored.ClientId));
            },
        };
    }

    public async Task<EditForm> EditAsync(Guid clientId, CancellationToken cancellationToken)
    {
        var (stored, places) = await source.ReadAsync(
            async (context, _) => (
                await context.RequireAsync<CachedStoredReagent>(clientId, cancellationToken).ConfigureAwait(false),
                await PlacesAsync(context, cancellationToken).ConfigureAwait(false)),
            cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Edit Reagent",
            Destination = stored.ReagentName ?? "",
            SubmitLabel = "Save",
            Fields =
            [
                new ChoiceField(Location, "Location", places, stored.StorageObjectServerId?.ToString(CultureInfo.InvariantCulture))
                {
                    EmptyMessage = "No storage locations on this computer.",
                },
                .. DetailFields(stored),
            ],
            Check = DetailProblem,
            Submit = async (values, token) =>
            {
                var location = values.Choice(Location) is { } id ? long.Parse(id, CultureInfo.InvariantCulture) : stored.StorageObjectServerId;
                await ChangeAsync(
                    clientId,
                    async (context, row) =>
                    {
                        Apply(row, values);
                        row.StorageObjectServerId = location;
                        row.StorageObjectName = await context.StorageObjects
                            .Where(place => place.ServerId == location)
                            .Select(place => place.ObjectName)
                            .FirstOrDefaultAsync(token)
                            .ConfigureAwait(false) ?? row.StorageObjectName;
                    },
                    token).ConfigureAwait(false);
                return new EditResult();
            },
        };
    }

    public async Task<EditForm> AccessAsync(Guid clientId, CancellationToken cancellationToken)
    {
        var (stored, groups, people) = await source.ReadAsync(
            async (context, _) =>
            {
                var row = await context.RequireAsync<CachedStoredReagent>(clientId, cancellationToken).ConfigureAwait(false);
                var names = await context.RecordAuthors
                    .Where(author => author.AuthorServerId != null && author.AuthorUsername != null
                        && row.AccessUsers.Contains(author.AuthorServerId.Value))
                    .Select(author => new { author.AuthorServerId, author.AuthorUsername })
                    .Distinct()
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);
                RowList<FormOption> users =
                [
                    .. row.AccessUsers.Select(id => new FormOption(
                        id.ToString(CultureInfo.InvariantCulture),
                        names.Find(author => author.AuthorServerId == id)?.AuthorUsername
                            ?? string.Create(CultureInfo.InvariantCulture, $"User {id}"))),
                ];
                return (row, await LabGroupOptions.LoadAsync(context, row.AccessLabGroups, cancellationToken).ConfigureAwait(false), users);
            },
            cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Manage Access",
            Destination = stored.ReagentName ?? "",
            SubmitLabel = "Save",
            Fields =
            [
                new SwitchField(Shareable, "Shareable", stored.Shareable),
                new SwitchField(Everyone, "Allow everyone to access", stored.AccessAll) { ShownWhen = Shareable },
                new ChecklistField(Groups, "Lab groups with access", groups, LabGroupOptions.Ids(stored.AccessLabGroups))
                {
                    EmptyMessage = LabGroupOptions.None, ShownWhen = Shareable,
                },
                new PeopleField(Users, "People with access", people) { Search = PeopleDirectory.For(source), ShownWhen = Shareable },
            ],
            Submit = async (values, token) =>
            {
                await ChangeAsync(
                    clientId,
                    (_, row) =>
                    {
                        row.Shareable = values.IsOn(Shareable);
                        row.AccessAll = row.Shareable && values.IsOn(Everyone);
                        var isListed = row.Shareable && !row.AccessAll;
                        row.AccessLabGroups = isListed ? LabGroupOptions.ServerIds(values.Chosen(Groups)) : [];
                        row.AccessUsers = isListed ? LabGroupOptions.ServerIds(values.Chosen(Users)) : [];
                        return Task.CompletedTask;
                    },
                    token).ConfigureAwait(false);
                return new EditResult();
            },
        };
    }

    public async Task<EditForm> DeleteAsync(Guid clientId, CancellationToken cancellationToken)
    {
        var stored = await RequireAsync(clientId, cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Delete Stored Reagent?",
            Message = $"\"{stored.ReagentName}\" and its stock history will be deleted. This can't be undone.",
            SubmitLabel = "Delete",
            IsDestructive = true,
            Submit = async (_, token) =>
            {
                var serverId = await source.ServerIdAsync<CachedStoredReagent>(clientId, token).ConfigureAwait(false);
                var isWaiting = false;
                if (serverId is { } id)
                {
                    try
                    {
                        await source.OnServerAsync(
                            (connection, _, running) => connection.DeleteAsync($"stored-reagents/{id}/", running), token).ConfigureAwait(false);
                    }
                    catch (ApiTransportException)
                    {
                        isWaiting = true;
                    }
                }

                await source.WriteAsync(
                    async context =>
                    {
                        await LocalRemoval.StoredReagentsAsync(context, [clientId], token).ConfigureAwait(false);
                        if (isWaiting)
                        {
                            await context.EnqueueAsync(new DeleteStoredReagentPayload(serverId!.Value), clientId, token).ConfigureAwait(false);
                        }
                    },
                    token).ConfigureAwait(false);
                return new EditResult(ClosesRecord: true);
            },
        };
    }

    public async Task<EditForm> RecordActionAsync(Guid clientId, CancellationToken cancellationToken)
    {
        var stored = await RequireAsync(clientId, cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Record Action",
            Destination = $"{stored.ReagentName}: {Quantities.WithUnit(stored.CurrentQuantity, stored.ReagentUnit)} left",
            SubmitLabel = "Save",
            Fields =
            [
                new ChoiceField(Action, "Action", [new FormOption("reserve", "Reserve"), new FormOption("add", "Add")], "reserve") { IsRequired = true },
                new NumberField(Quantity, string.IsNullOrEmpty(stored.ReagentUnit) ? "Quantity" : $"Quantity ({stored.ReagentUnit})") { IsRequired = true },
                new TextField(Notes, "Notes (optional)") { IsMultiline = true },
            ],
            Check = values => values.Number(Quantity) is > 0 ? null : "The quantity has to be more than zero.",
            Submit = async (values, token) =>
            {
                var action = new CachedReagentAction
                {
                    StoredReagentClientId = clientId,
                    ActionType = values.Choice(Action)!,
                    Quantity = values.Number(Quantity)!.Value,
                    Notes = Optional(values, Notes),
                    CreatedAt = source.Clock.GetUtcNow(),
                };
                await source.WriteAsync(
                    async context =>
                    {
                        var row = await context.RequireAsync<CachedStoredReagent>(clientId, token).ConfigureAwait(false);
                        row.CurrentQuantity += action.ActionType == "add" ? action.Quantity : -action.Quantity;
                        context.Add(action);
                        await source.SendLaterAsync(context, OutboxOperationType.CreateReagentAction, action.ClientId, token).ConfigureAwait(false);
                    },
                    token).ConfigureAwait(false);
                return new EditResult();
            },
        };
    }

    public async Task<EditForm> NotifyAsync(Guid clientId, CancellationToken cancellationToken)
    {
        var (serverId, user, subscription) = await source.ReadAsync(
            async (context, viewer) =>
            {
                var id = await context.RequireServerIdAsync<CachedStoredReagent>(clientId, cancellationToken).ConfigureAwait(false);
                return (id, viewer.UserId, await context.ReagentSubscriptions
                    .FirstOrDefaultAsync(row => row.StoredReagentServerId == id, cancellationToken).ConfigureAwait(false));
            },
            cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Notifications",
            SubmitLabel = "Save",
            Fields =
            [
                new SwitchField(Notify, "Low stock", subscription is { NotifyOnLowStock: true }),
                new SwitchField(NotifyExpiry, "Expiry", subscription is { NotifyOnExpiry: true }),
            ],
            Submit = async (values, token) =>
            {
                var subscriber = user ?? throw new SyncException("Sync once first, so Cupcake knows which account is yours.");
                await source.OnServerAsync(
                    (_, services, running) => services.Inventory.SubscribeAsync(
                        new CreateReagentSubscriptionRequest
                        {
                            User = subscriber,
                            StoredReagent = serverId,
                            NotifyOnLowStock = values.IsOn(Notify),
                            NotifyOnExpiry = values.IsOn(NotifyExpiry),
                        },
                        running),
                    token).ConfigureAwait(false);
                return new EditResult();
            },
        };
    }

    public async Task<EditForm> AddDocumentAsync(Guid clientId, CancellationToken cancellationToken)
    {
        RowList<FormOption> folders = [];
        await source.OnServerAsync(
            async (connection, _, running) =>
            {
                var page = await connection.Client.GetAsync<PaginatedResponse<AnnotationFolderDto>>(
                    "annotation-folders/", [new("resource_type", "file")], cancellationToken: running).ConfigureAwait(false);
                folders =
                [
                    .. page.Results.Where(folder => DocumentFolders.Contains(folder.FolderName))
                        .Select(folder => new FormOption(folder.Id.ToString(CultureInfo.InvariantCulture), folder.FolderName)),
                ];
            },
            cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Add Document",
            SubmitLabel = "Add",
            Fields =
            [
                new ChoiceField(Folder, "Folder", folders, folders.Count > 0 ? folders[0].Id : null)
                {
                    IsRequired = true, EmptyMessage = "This server has no document folders.",
                },
                new TextField(Notes, "Note") { IsRequired = true, IsMultiline = true },
            ],
            Submit = async (values, token) =>
            {
                await source.OnServerAsync(
                    async (connection, services, running) =>
                    {
                        var stored = await connection.ReadAsync(context => context.RequireServerIdAsync<CachedStoredReagent>(clientId, running))
                            .ConfigureAwait(false);
                        await connection.PostAsync<CreateStoredReagentAnnotationRequest, StoredReagentAnnotationDto>(
                            "stored-reagent-annotations/",
                            new CreateStoredReagentAnnotationRequest
                            {
                                StoredReagent = stored,
                                Folder = long.Parse(values.Choice(Folder)!, CultureInfo.InvariantCulture),
                                AnnotationData = new AnnotationDataRequest { AnnotationType = "text", Annotation = values.Text(Notes) },
                            },
                            running).ConfigureAwait(false);
                        await services.Inventory.RefreshDocumentsAsync(stored, running).ConfigureAwait(false);
                    },
                    token).ConfigureAwait(false);
                return new EditResult();
            },
        };
    }

    public EditForm DeleteDocument(long serverId) => new()
    {
        Title = "Delete Document?",
        Message = "This can't be undone.",
        SubmitLabel = "Delete",
        IsDestructive = true,
        Submit = async (_, token) =>
        {
            await source.OnServerAsync(
                async (connection, _, running) =>
                {
                    await connection.DeleteAsync($"stored-reagent-annotations/{serverId}/", running).ConfigureAwait(false);
                    await connection.SaveAsync(
                        async context => context.RemoveRange(await context.StoredReagentAnnotations
                            .Where(row => row.ServerId == serverId).ToListAsync(running).ConfigureAwait(false)),
                        running).ConfigureAwait(false);
                },
                token).ConfigureAwait(false);
            return new EditResult();
        },
    };

    private static RowList<FormField> DetailFields(CachedStoredReagent row) =>
    [
        new NumberField(Weight, "Molecular weight in g/mol (optional)", row.MolecularWeight),
        new TextField(Barcode, "Barcode (optional)", row.Barcode ?? ""),
        new SwitchField(Expires, "Has an expiration date", !string.IsNullOrEmpty(row.ExpirationDate)),
        new DayField(ExpiresOn, "Expiration date", Day(row.ExpirationDate)) { ShownWhen = Expires },
        new NumberField(LowStock, "Low stock threshold (optional)", row.LowStockThreshold),
        new SwitchField(Notify, "Notify on low stock", row.NotifyOnLowStock),
        new TextField(Notes, "Notes (optional)", row.Notes ?? "") { IsMultiline = true },
        new PhotoField(Photo, string.IsNullOrEmpty(row.PngBase64) ? "Photo (optional)" : "Replace the photo (optional)"),
        .. string.IsNullOrEmpty(row.PngBase64) ? new FormField[0] : [new SwitchField(RemovePhoto, "Remove the photo", false)],
    ];

    private static string? DetailProblem(FormValues values) =>
        values.Number(Weight) is <= 0 ? "The molecular weight has to be more than zero."
        : values.Number(LowStock) is < 0 ? "The low stock threshold can't be negative."
        : values.IsOn(Expires) && values.Day(ExpiresOn) is null ? "Choose the expiration date."
        : null;

    private static void Apply(CachedStoredReagent row, FormValues values)
    {
        row.MolecularWeight = values.Number(Weight);
        row.Barcode = Optional(values, Barcode);
        row.ExpirationDate = values.IsOn(Expires) ? values.Day(ExpiresOn)?.ToString(DayFormat, CultureInfo.InvariantCulture) : null;
        row.LowStockThreshold = values.Number(LowStock);
        row.NotifyOnLowStock = values.IsOn(Notify);
        row.Notes = Optional(values, Notes);
        row.PngBase64 = values.Choice(Photo) ?? (values.Has(RemovePhoto) && values.IsOn(RemovePhoto) ? null : row.PngBase64);
    }

    private static string? Optional(FormValues values, string key) => values.Text(key) is { Length: > 0 } text ? text : null;

    private static DateOnly? Day(string? value) =>
        DateOnly.TryParseExact(value, DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;

    private static async Task<RowList<FormOption>> PlacesAsync(NotebookContext context, CancellationToken cancellationToken)
    {
        var tree = await StorageTree.LoadAsync(context, cancellationToken).ConfigureAwait(false);
        var ids = await context.StorageObjects.Select(row => row.ServerId).ToListAsync(cancellationToken).ConfigureAwait(false);
        return
        [
            .. ids.Select(id => new FormOption(id.ToString(CultureInfo.InvariantCulture), tree.PathOf(id)))
                .OrderBy(option => option.Label, StringComparer.CurrentCultureIgnoreCase),
        ];
    }

    private Task ChangeAsync(Guid clientId, Func<NotebookContext, CachedStoredReagent, Task> change, CancellationToken cancellationToken) =>
        source.WriteAsync(
            async context =>
            {
                var row = await context.RequireAsync<CachedStoredReagent>(clientId, cancellationToken).ConfigureAwait(false);
                await change(context, row).ConfigureAwait(false);
                row.UpdatedAt = source.Clock.GetUtcNow();
                var isQueued = await context.OutboxEntries
                    .AnyAsync(
                        entry => entry.RelatedClientId == clientId && entry.OperationType == OutboxOperationType.UpdateStoredReagent
                            && entry.Status == OutboxEntryStatus.Pending,
                        cancellationToken)
                    .ConfigureAwait(false);
                if (!isQueued)
                {
                    await source.SendLaterAsync(context, OutboxOperationType.UpdateStoredReagent, clientId, cancellationToken).ConfigureAwait(false);
                }
            },
            cancellationToken);

    private Task<CachedStoredReagent> RequireAsync(Guid clientId, CancellationToken cancellationToken) =>
        source.ReadAsync((context, _) => context.RequireAsync<CachedStoredReagent>(clientId, cancellationToken), cancellationToken);
}

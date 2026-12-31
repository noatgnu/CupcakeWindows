using Cupcake.Core.Browsing;
using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Editing;

internal sealed class StorageForms(BrowseSource source)
{
    private const string Name = "name";
    private const string Type = "type";
    private const string Description = "description";
    private const string Groups = "groups";
    private static readonly RowList<FormOption> Types =
        [.. new[] { "shelf", "box", "fridge", "freezer", "room", "building", "floor", "other" }.Select(type => new FormOption(type, Labels.Status(type)))];

    public EditForm New(long? parent) => new()
    {
        Title = "New Location",
        SubmitLabel = "Create",
        Fields = Fields("", "shelf", ""),
        Submit = async (values, token) =>
        {
            await source.OnServerAsync(
                async (connection, services, running) =>
                {
                    var dto = await connection.PostAsync<CreateStorageObjectRequest, StorageObjectDto>(
                        "storage-objects/",
                        new CreateStorageObjectRequest
                        {
                            ObjectName = values.Text(Name),
                            ObjectType = values.Choice(Type)!,
                            ObjectDescription = values.Text(Description) is { Length: > 0 } text ? text : null,
                            StoredAt = parent,
                        },
                        running).ConfigureAwait(false);
                    await services.Inventory.StoreLocationAsync(dto, running).ConfigureAwait(false);
                },
                token).ConfigureAwait(false);
            return new EditResult();
        },
    };

    public async Task<EditForm> EditAsync(long serverId, CancellationToken cancellationToken)
    {
        var place = await RequireAsync(serverId, cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Edit Location",
            SubmitLabel = "Save",
            Fields = Fields(place.ObjectName, place.ObjectType, place.ObjectDescription ?? ""),
            Submit = async (values, token) =>
            {
                await source.OnServerAsync(
                    async (connection, services, running) =>
                    {
                        var dto = await connection.PatchAsync<UpdateStorageObjectRequest, StorageObjectDto>(
                            $"storage-objects/{serverId}/",
                            new UpdateStorageObjectRequest
                            {
                                ObjectName = values.Text(Name), ObjectType = values.Choice(Type), ObjectDescription = values.Text(Description),
                            },
                            running).ConfigureAwait(false);
                        await services.Inventory.StoreLocationAsync(dto, running).ConfigureAwait(false);
                    },
                    token).ConfigureAwait(false);
                return new EditResult();
            },
        };
    }

    public async Task<EditForm> DeleteAsync(long serverId, CancellationToken cancellationToken)
    {
        var place = await RequireAsync(serverId, cancellationToken).ConfigureAwait(false);
        var (locations, reagents) = await source.ReadAsync(
            async (context, _) =>
            {
                var inside = (await StorageTree.LoadAsync(context, cancellationToken).ConfigureAwait(false)).Inside(serverId).ToList();
                return (inside.Count - 1, await context.StoredReagents
                    .CountAsync(row => row.StorageObjectServerId != null && inside.Contains(row.StorageObjectServerId.Value), cancellationToken)
                    .ConfigureAwait(false));
            },
            cancellationToken).ConfigureAwait(false);
        var contents = $" {Quantities.Count(locations, "location")} and {Quantities.Count(reagents, "stored reagent")} inside it are deleted too.";
        return new EditForm
        {
            Title = "Delete Location?",
            Message = $"\"{place.ObjectName}\" will be deleted.{(locations + reagents > 0 ? contents : "")} This can't be undone.",
            SubmitLabel = "Delete",
            IsDestructive = true,
            Submit = async (_, token) =>
            {
                await source.OnServerAsync(
                    (connection, _, running) => connection.DeleteAsync($"storage-objects/{serverId}/", running), token).ConfigureAwait(false);
                await source.WriteAsync(context => LocalRemoval.LocationAsync(context, serverId, token), token).ConfigureAwait(false);
                return new EditResult();
            },
        };
    }

    public async Task<EditForm> AccessAsync(long serverId, CancellationToken cancellationToken)
    {
        var place = await RequireAsync(serverId, cancellationToken).ConfigureAwait(false);
        var groups = await source.ReadAsync(
            (context, _) => LabGroupOptions.LoadAsync(context, place.AccessLabGroups, cancellationToken), cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Manage Access",
            Destination = place.ObjectName,
            SubmitLabel = "Save",
            Fields =
            [
                new ChecklistField(Groups, "Lab groups with access", groups, LabGroupOptions.Ids(place.AccessLabGroups))
                {
                    EmptyMessage = LabGroupOptions.None,
                },
            ],
            Submit = async (values, token) =>
            {
                await source.WriteAsync(
                    async context =>
                    {
                        var row = await context.StorageObjects.FindAsync([serverId], token).ConfigureAwait(false)
                            ?? throw new SyncException(RowQueries.MissingRow);
                        row.AccessLabGroups = LabGroupOptions.ServerIds(values.Chosen(Groups));
                        if (source.Sync is not null)
                        {
                            await context.EnqueueAsync(new UpdateStorageObjectAccessPayload(serverId), Guid.NewGuid(), token).ConfigureAwait(false);
                        }
                    },
                    token).ConfigureAwait(false);
                return new EditResult();
            },
        };
    }

    private static RowList<FormField> Fields(string name, string type, string description) =>
    [
        new TextField(Name, "Name", name) { IsRequired = true },
        new ChoiceField(Type, "Type", Types.Any(option => option.Id == type) ? Types : [.. Types, new FormOption(type, Labels.Status(type))], type)
        {
            IsRequired = true,
        },
        new TextField(Description, "Description (optional)", description) { IsMultiline = true },
    ];

    private Task<CachedStorageObject> RequireAsync(long serverId, CancellationToken cancellationToken) => source.ReadAsync(
        async (context, _) => await context.StorageObjects.FirstOrDefaultAsync(row => row.ServerId == serverId, cancellationToken).ConfigureAwait(false)
            ?? throw new SyncException(RowQueries.MissingRow),
        cancellationToken);
}

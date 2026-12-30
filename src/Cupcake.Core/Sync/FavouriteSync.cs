using System.Net;
using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Sync;

internal sealed class FavouriteSync(SyncConnection connection)
{
    public async Task SendAsync(Guid clientId, CancellationToken cancellationToken)
    {
        using var context = connection.Notebook.CreateContext();
        var row = await context.FavouriteMetadataOptions.FindAsync([clientId], cancellationToken).ConfigureAwait(false);
        if (row is null or { ServerId: not null } or { PendingDeletion: true })
        {
            return;
        }

        var dto = await connection.PostAsync<CreateFavouriteMetadataOptionRequest, FavouriteMetadataOptionDto>(
            "favourite-options/",
            new CreateFavouriteMetadataOptionRequest
            {
                Name = row.Name,
                Type = row.Type,
                Value = row.Value ?? "",
                DisplayValue = row.DisplayValue,
                User = row.UserId,
                LabGroup = row.LabGroupId,
                IsGlobal = row.IsGlobal,
            },
            cancellationToken).ConfigureAwait(false);
        await connection.LinkAsync<CachedFavouriteMetadataOption>(
            clientId,
            dto.Id,
            linked => Apply(linked, dto),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task RefreshAsync(FavouriteOwner owner, string? columnName, CancellationToken cancellationToken)
    {
        KeyValuePair<string, string> filter = owner switch
        {
            FavouriteOwner.User(var id) => SyncConnection.Filter("user_id", id),
            FavouriteOwner.LabGroup(var id) => SyncConnection.Filter("lab_group_id", id),
            _ => new("is_global", "true"),
        };
        IEnumerable<KeyValuePair<string, string>> query = columnName is null ? [filter] : [filter, new("name", columnName)];
        var known = await connection.ReadAsync(context => Owned(context, owner, columnName).Select(row => row.ServerId).ToListAsync(cancellationToken))
            .ConfigureAwait(false);
        var dtos = await connection.Client.GetAllAsync<FavouriteMetadataOptionDto>(
            "favourite-options/", query, cancellationToken: cancellationToken).ConfigureAwait(false);
        var gone = known.Except(dtos.Select(dto => (long?)dto.Id)).ToList();
        await connection.SaveAsync(
            async context =>
            {
                context.RemoveRange(await context.FavouriteMetadataOptions
                    .Where(row => gone.Contains(row.ServerId) && !row.PendingDeletion)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false));
                await context.UpsertLinkedAsync(
                    dtos,
                    dto => dto.Id,
                    dto => new CachedFavouriteMetadataOption { Name = dto.Name, Type = dto.Type },
                    (row, dto) =>
                    {
                        if (row.PendingDeletion)
                        {
                            return;
                        }

                        Apply(row, dto);
                        row.UserId = owner is FavouriteOwner.User user ? user.Id : row.UserId;
                        row.LabGroupId = owner is FavouriteOwner.LabGroup group ? group.Id : row.LabGroupId;
                    },
                    cancellationToken).ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteAsync(long serverId, CancellationToken cancellationToken)
    {
        try
        {
            await connection.DeleteAsync($"favourite-options/{serverId}/", cancellationToken).ConfigureAwait(false);
        }
        catch (ApiHttpException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
        }

        await connection.RemoveLinkedAsync<CachedFavouriteMetadataOption>(serverId, cancellationToken).ConfigureAwait(false);
    }

    private static IQueryable<CachedFavouriteMetadataOption> Owned(NotebookContext context, FavouriteOwner owner, string? columnName)
    {
        var rows = context.FavouriteMetadataOptions.Where(row => row.ServerId != null && !row.PendingDeletion);
        rows = owner switch
        {
            FavouriteOwner.User(var id) => rows.Where(row => row.UserId == id && row.LabGroupId == null && !row.IsGlobal),
            FavouriteOwner.LabGroup(var id) => rows.Where(row => row.LabGroupId == id && !row.IsGlobal),
            _ => rows.Where(row => row.IsGlobal),
        };
        return columnName is null ? rows : rows.Where(row => row.Name.ToLower().Contains(columnName.ToLower()));
    }

    private static void Apply(CachedFavouriteMetadataOption row, FavouriteMetadataOptionDto dto)
    {
        row.Name = dto.Name;
        row.Type = dto.Type;
        row.Value = dto.Value;
        row.DisplayValue = dto.DisplayValue;
        row.UserUsername = dto.UserUsername;
        row.LabGroupName = dto.LabGroupName;
        row.IsGlobal = dto.IsGlobal;
    }
}

using System.Net;
using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks.Entities;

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
            linked =>
            {
                linked.Name = dto.Name;
                linked.Type = dto.Type;
                linked.Value = dto.Value;
                linked.DisplayValue = dto.DisplayValue;
                linked.UserUsername = dto.UserUsername;
                linked.LabGroupName = dto.LabGroupName;
                linked.IsGlobal = dto.IsGlobal;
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
}

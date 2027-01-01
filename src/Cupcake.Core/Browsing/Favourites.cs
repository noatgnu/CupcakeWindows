using Cupcake.Core.Networking;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Browsing;

public enum FavouriteScope
{
    Personal,
    LabGroup,
    Global,
}

public sealed record FavouriteGroup(long ServerId, string Name)
{
    public override string ToString() => Name;
}

public sealed record Favourite(Guid ClientId, string ColumnName, string Value, string DisplayName, string LabGroup)
{
    public string Label => DisplayName.Length > 0 ? DisplayName : Value;

    public override string ToString() => Label;
}

public sealed class Favourites
{
    private const string Path = "favourite-options";
    private readonly BrowseSource source;

    internal Favourites(BrowseSource source)
    {
        this.source = source;
    }

    public event Action? Changed;

    public Task<IReadOnlyList<FavouriteGroup>> GroupsAsync(CancellationToken cancellationToken = default) => source.ReadAsync<IReadOnlyList<FavouriteGroup>>(
        async (context, _) => await context.LabGroups
            .OrderBy(row => row.Name)
            .Select(row => new FavouriteGroup(row.ServerId, row.Name))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false),
        cancellationToken);

    public Task<IReadOnlyList<Favourite>> ListAsync(
        FavouriteScope scope, long? labGroup, string? columnName, CancellationToken cancellationToken = default) => source.ReadAsync<IReadOnlyList<Favourite>>(
        async (context, viewer) =>
        {
            if (OwnerOf(scope, labGroup, viewer.UserId) is not { } owner)
            {
                return [];
            }

            var rows = await owner.Of(context.FavouriteMetadataOptions)
                .Where(row => !row.PendingDeletion && (columnName == null || row.Name == columnName))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            return
            [
                .. rows
                    .Select(row => new Favourite(row.ClientId, row.Name, row.Value ?? "", row.DisplayValue ?? "", row.LabGroupName ?? ""))
                    .OrderBy(row => row.Label, StringComparer.CurrentCultureIgnoreCase),
            ];
        },
        cancellationToken);

    public async Task RefreshAsync(string? columnName, CancellationToken cancellationToken = default)
    {
        if (source is not { IsConnected: true, Sync: { } sync })
        {
            return;
        }

        var groups = await GroupsAsync(cancellationToken).ConfigureAwait(false);
        var user = await source.ReadAsync((_, viewer) => Task.FromResult(viewer.UserId), cancellationToken).ConfigureAwait(false);
        FavouriteOwner[] owners =
        [
            .. user is null ? Array.Empty<FavouriteOwner>() : [new FavouriteOwner.User(user)],
            .. groups.Select(group => new FavouriteOwner.LabGroup(group.ServerId)),
            new FavouriteOwner.Everyone(),
        ];
        foreach (var owner in owners)
        {
            await sync.Records.FavouritesAsync(owner, columnName, cancellationToken).ConfigureAwait(false);
        }
    }

    internal async Task AddAsync(
        FavouriteScope scope, long? labGroup, CachedFavouriteMetadataOption row, CancellationToken cancellationToken)
    {
        await source.ReadAsync(
            async (context, viewer) =>
            {
                row.UserId = scope == FavouriteScope.Personal ? viewer.UserId : null;
                row.LabGroupId = scope == FavouriteScope.LabGroup ? labGroup : null;
                row.LabGroupName = (await context.LabGroups.FirstOrDefaultAsync(group => group.ServerId == row.LabGroupId, cancellationToken).ConfigureAwait(false))?.Name;
                row.IsGlobal = scope == FavouriteScope.Global;
                return true;
            },
            cancellationToken).ConfigureAwait(false);
        if (source.Sync is { } sync)
        {
            await sync.WithoutSendingAsync(() => SendAsync(sync, row, cancellationToken), cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await source.WriteAsync(
                context =>
                {
                    context.Add(row);
                    return Task.CompletedTask;
                },
                cancellationToken).ConfigureAwait(false);
        }

        Changed?.Invoke();
    }

    internal async Task RemoveAsync(Guid clientId, CancellationToken cancellationToken)
    {
        if (await source.ServerIdAsync<CachedFavouriteMetadataOption>(clientId, cancellationToken).ConfigureAwait(false) is not { } serverId)
        {
            await source.RemoveAsync<CachedFavouriteMetadataOption>(
                clientId,
                Path,
                async context =>
                {
                    context.RemoveRange(await context.OutboxEntries
                        .Where(entry => entry.RelatedClientId == clientId).ToListAsync(cancellationToken).ConfigureAwait(false));
                    context.RemoveRange(await context.FavouriteMetadataOptions
                        .Where(row => row.ClientId == clientId).ToListAsync(cancellationToken).ConfigureAwait(false));
                    return [];
                },
                cancellationToken).ConfigureAwait(false);
        }
        else if (!source.IsConnected)
        {
            await RemoveLaterAsync(clientId, serverId, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            try
            {
                await source.OnServerAsync((_, services, running) => services.Favourites.DeleteAsync(serverId, running), cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (ApiTransportException)
            {
                await RemoveLaterAsync(clientId, serverId, cancellationToken).ConfigureAwait(false);
            }
        }

        Changed?.Invoke();
    }

    private static FavouriteOwner? OwnerOf(FavouriteScope scope, long? labGroup, long? user) => scope switch
    {
        FavouriteScope.Personal => new FavouriteOwner.User(user),
        FavouriteScope.LabGroup => labGroup is { } group ? new FavouriteOwner.LabGroup(group) : null,
        _ => new FavouriteOwner.Everyone(),
    };

    private async Task SendAsync(NotebookSync sync, CachedFavouriteMetadataOption row, CancellationToken cancellationToken)
    {
        var entryId = Guid.Empty;
        await source.WriteAsync(
            async context =>
            {
                context.Add(row);
                entryId = (await context.EnqueueAsync(OutboxOperationType.CreateFavouriteMetadataOption, row.ClientId, cancellationToken)
                    .ConfigureAwait(false)).Id;
            },
            cancellationToken).ConfigureAwait(false);
        if (!source.IsConnected)
        {
            return;
        }

        try
        {
            using (IdempotencyKey.Use(entryId.ToString()))
            {
                await sync.Records.EditAsync((_, services, running) => services.Favourites.SendAsync(row.ClientId, running), cancellationToken)
                    .ConfigureAwait(false);
            }
        }
        catch (ApiTransportException)
        {
            return;
        }
        catch (ApiHttpException waiting) when (waiting.IsIdempotentRequestInProgress)
        {
            return;
        }
        catch (ApiException)
        {
            await ForgetAsync(entryId, row.ClientId).ConfigureAwait(false);
            throw;
        }

        await ForgetAsync(entryId, null).ConfigureAwait(false);
    }

    private Task ForgetAsync(Guid entryId, Guid? rowId) => source.WriteAsync(
        async context =>
        {
            context.RemoveRange(await context.OutboxEntries.Where(entry => entry.Id == entryId).ToListAsync().ConfigureAwait(false));
            context.RemoveRange(await context.FavouriteMetadataOptions.Where(row => row.ClientId == rowId).ToListAsync().ConfigureAwait(false));
        },
        CancellationToken.None);

    private Task RemoveLaterAsync(Guid clientId, long serverId, CancellationToken cancellationToken) => source.WriteAsync(
        async context =>
        {
            var row = await context.RequireAsync<CachedFavouriteMetadataOption>(clientId, cancellationToken).ConfigureAwait(false);
            if (row.PendingDeletion)
            {
                return;
            }

            row.PendingDeletion = true;
            await context.EnqueueAsync(new DeleteFavouriteMetadataOptionPayload(serverId), clientId, cancellationToken).ConfigureAwait(false);
        },
        cancellationToken);
}

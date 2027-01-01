using Cupcake.Core.Notebooks.Entities;

namespace Cupcake.Core.Sync;

public abstract record FavouriteOwner
{
    private FavouriteOwner()
    {
    }

    public sealed record User(long? Id) : FavouriteOwner;

    public sealed record LabGroup(long Id) : FavouriteOwner;

    public sealed record Everyone : FavouriteOwner;

    internal IQueryable<CachedFavouriteMetadataOption> Of(IQueryable<CachedFavouriteMetadataOption> rows) => this switch
    {
        User(var id) => rows.Where(row => row.UserId == id && row.LabGroupId == null && !row.IsGlobal),
        LabGroup(var id) => rows.Where(row => row.LabGroupId == id && !row.IsGlobal),
        _ => rows.Where(row => row.IsGlobal),
    };
}

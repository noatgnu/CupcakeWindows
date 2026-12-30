namespace Cupcake.Core.Sync;

public abstract record FavouriteOwner
{
    private FavouriteOwner()
    {
    }

    public sealed record User(long Id) : FavouriteOwner;

    public sealed record LabGroup(long Id) : FavouriteOwner;

    public sealed record Everyone : FavouriteOwner;
}

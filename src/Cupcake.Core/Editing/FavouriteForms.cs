using Cupcake.Core.Browsing;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;

namespace Cupcake.Core.Editing;

internal sealed class FavouriteForms(BrowseSource source)
{
    public static EditForm Open() => new()
    {
        Title = "My Favourites",
        SubmitLabel = "Open",
        RunsAtOnce = true,
        Submit = (_, _) => Task.FromResult(new EditResult(new RecordLink.Favourites())),
    };

    public async Task<EditForm> DeleteAsync(Guid clientId, CancellationToken cancellationToken)
    {
        var row = await source.ReadAsync(
            (context, _) => context.RequireAsync<CachedFavouriteMetadataOption>(clientId, cancellationToken), cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Delete Favourite?",
            Message = $"“{(string.IsNullOrEmpty(row.DisplayValue) ? row.Value : row.DisplayValue)}” is no longer offered for {row.Name}. Tables that use it keep their values.",
            SubmitLabel = "Delete",
            IsDestructive = true,
            Submit = async (_, token) =>
            {
                await source.Favourites.RemoveAsync(clientId, token).ConfigureAwait(false);
                return new EditResult();
            },
        };
    }
}

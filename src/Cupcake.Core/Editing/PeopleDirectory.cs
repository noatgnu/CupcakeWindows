using System.Globalization;
using Cupcake.Core.Browsing;
using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;

namespace Cupcake.Core.Editing;

internal static class PeopleDirectory
{
    public static PeopleSearch For(BrowseSource source) => async (search, cancellationToken) =>
    {
        List<FormOption> found = [];
        await source.OnServerAsync(
            async (connection, _, running) =>
            {
                var page = await connection.Client.GetAsync<PaginatedResponse<UserDto>>(
                    "users/", [new("search", search)], cancellationToken: running).ConfigureAwait(false);
                found.AddRange(page.Results.Select(user => new FormOption(user.Id.ToString(CultureInfo.InvariantCulture), user.Username)));
            },
            cancellationToken).ConfigureAwait(false);
        return found;
    };
}

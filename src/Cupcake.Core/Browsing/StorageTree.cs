using Cupcake.Core.Notebooks;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Browsing;

internal sealed class StorageTree(IReadOnlyDictionary<long, StorageTree.Place> places)
{
    public IEnumerable<Place> ChildrenOf(long? parent) => places.Values
        .Where(place => place.Parent == parent)
        .OrderBy(place => place.Name, StringComparer.CurrentCultureIgnoreCase);

    public static async Task<StorageTree> LoadAsync(NotebookContext context, CancellationToken cancellationToken) => new(
        await context.StorageObjects
            .Select(row => new Place(row.ServerId, row.ObjectName, row.ObjectType, row.StoredAtServerId))
            .ToDictionaryAsync(place => place.Id, cancellationToken)
            .ConfigureAwait(false));

    public IReadOnlyList<Place> Ancestry(long? location)
    {
        var path = new List<Place>();
        while (location is { } id && places.TryGetValue(id, out var place) && !path.Contains(place))
        {
            path.Insert(0, place);
            location = place.Parent;
        }

        return path;
    }

    public string PathOf(long? location) => string.Join(" > ", Ancestry(location).Select(place => place.Name));

    public IReadOnlySet<long> Inside(long location)
    {
        var children = places.Values.ToLookup(place => place.Parent, place => place.Id);
        var found = new HashSet<long> { location };
        var remaining = new Queue<long>([location]);
        while (remaining.TryDequeue(out var id))
        {
            foreach (var child in children[id].Where(found.Add))
            {
                remaining.Enqueue(child);
            }
        }

        return found;
    }

    internal sealed record Place(long Id, string Name, string Type, long? Parent);
}

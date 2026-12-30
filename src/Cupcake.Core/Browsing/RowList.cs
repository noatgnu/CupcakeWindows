using System.Collections;
using System.Runtime.CompilerServices;

namespace Cupcake.Core.Browsing;

[CollectionBuilder(typeof(RowList), nameof(RowList.Create))]
public sealed class RowList<T>(IReadOnlyList<T> items) : IReadOnlyList<T>, IEquatable<RowList<T>>
{
    public int Count => items.Count;

    public T this[int index] => items[index];

    public bool Equals(RowList<T>? other) => other is not null && (ReferenceEquals(this, other) || items.SequenceEqual(other));

    public override bool Equals(object? obj) => Equals(obj as RowList<T>);

    public override int GetHashCode() => items.Aggregate(items.Count, HashCode.Combine);

    public IEnumerator<T> GetEnumerator() => items.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

public static class RowList
{
    public static RowList<T> Create<T>(ReadOnlySpan<T> items) => new(items.ToArray());
}

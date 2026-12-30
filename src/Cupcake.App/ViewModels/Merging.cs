using System.Collections.ObjectModel;

namespace Cupcake.App.ViewModels;

public static class Merging
{
    public static void ReplaceWith<T>(this ObservableCollection<T> shown, IReadOnlyList<T> wanted)
    {
        var start = 0;
        while (start < shown.Count && start < wanted.Count && Equals(shown[start], wanted[start]))
        {
            start++;
        }

        var end = 0;
        while (end < shown.Count - start && end < wanted.Count - start && Equals(shown[^(end + 1)], wanted[^(end + 1)]))
        {
            end++;
        }

        var replaced = Math.Min(shown.Count, wanted.Count) - end;
        for (var index = start; index < replaced; index++)
        {
            shown[index] = wanted[index];
        }

        while (shown.Count > wanted.Count)
        {
            shown.RemoveAt(Math.Max(replaced, start));
        }

        for (var index = Math.Max(replaced, start); shown.Count < wanted.Count; index++)
        {
            shown.Insert(index, wanted[index]);
        }
    }
}

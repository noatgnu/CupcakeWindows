using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Cupcake.App.Controls;

internal sealed class VisibleItems<TKey, TView>(Canvas canvas, Func<TView> create, Action<TView, TKey> show)
    where TKey : struct
    where TView : FrameworkElement
{
    private readonly Dictionary<TKey, TView> shown = [];
    private readonly Stack<TView> spare = new();

    public IEnumerable<TView> Views => shown.Values;

    public TView? Find(TKey key) => shown.GetValueOrDefault(key);

    public void Update(IReadOnlySet<TKey> wanted, bool refreshes)
    {
        foreach (var (key, view) in shown.Where(entry => !wanted.Contains(entry.Key)).ToList())
        {
            shown.Remove(key);
            view.Visibility = Visibility.Collapsed;
            spare.Push(view);
        }

        foreach (var key in wanted)
        {
            var isNew = !shown.TryGetValue(key, out var view);
            if (isNew)
            {
                if (!spare.TryPop(out view))
                {
                    view = create();
                    canvas.Children.Add(view);
                }

                view.Visibility = Visibility.Visible;
                shown[key] = view;
            }

            if (isNew || refreshes)
            {
                show(view!, key);
            }
        }
    }
}

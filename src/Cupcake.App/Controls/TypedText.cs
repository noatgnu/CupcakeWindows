using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Cupcake.App.Controls;

internal static class TypedText
{
    public static string Of(AutoSuggestBox box) => FindEditor(box)?.Text ?? box.Text;

    private static TextBox? FindEditor(DependencyObject parent)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            if ((child as TextBox ?? FindEditor(child)) is { } editor)
            {
                return editor;
            }
        }

        return null;
    }
}

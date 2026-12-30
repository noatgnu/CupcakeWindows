using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace Cupcake.App.Controls;

public sealed partial class WrapPanel : Panel
{
    public double Spacing { get; set; }

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (var child in Children)
        {
            child.Measure(new Size(availableSize.Width, double.PositiveInfinity));
        }

        return Place(availableSize.Width, (_, _) => { });
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Place(finalSize.Width, (child, position) => child.Arrange(new Rect(position, child.DesiredSize)));
        return finalSize;
    }

    private Size Place(double width, Action<UIElement, Point> arrange)
    {
        double left = 0, top = 0, lineHeight = 0, widest = 0;
        foreach (var child in Children.Where(child => child.DesiredSize.Width > 0))
        {
            if (left > 0 && left + child.DesiredSize.Width > width)
            {
                left = 0;
                top += lineHeight + Spacing;
                lineHeight = 0;
            }

            arrange(child, new Point(left, top));
            widest = Math.Max(widest, left + child.DesiredSize.Width);
            lineHeight = Math.Max(lineHeight, child.DesiredSize.Height);
            left += child.DesiredSize.Width + Spacing;
        }

        return new Size(widest, top + lineHeight);
    }
}

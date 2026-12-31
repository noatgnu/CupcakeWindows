using System.Globalization;
using Cupcake.Core.Browsing.Text;
using Microsoft.UI;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;

namespace Cupcake.App.Controls;

public static class SketchView
{
    public static Canvas Draw(SketchDrawing sketch)
    {
        var background = Read(sketch.BackgroundColor) ?? Colors.White;
        var canvas = new Canvas
        {
            Width = sketch.Width,
            Height = sketch.Height,
            Background = new SolidColorBrush(background),
            Clip = new RectangleGeometry { Rect = new Rect(0, 0, sketch.Width, sketch.Height) },
        };
        foreach (var stroke in sketch.Strokes.Where(stroke => stroke.Points.Count > 0))
        {
            canvas.Children.Add(LineFor(stroke, background));
        }

        return canvas;
    }

    public static Polyline LineFor(SketchStroke stroke, Color background)
    {
        var line = new Polyline
        {
            Stroke = new SolidColorBrush(stroke.Color == SketchStroke.Eraser ? background : Read(stroke.Color) ?? Colors.Black),
            StrokeThickness = Math.Max(stroke.Width, 0.5),
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
        };
        foreach (var point in stroke.Points)
        {
            line.Points.Add(new Point(point.X, point.Y));
        }

        if (stroke.Points.Count == 1)
        {
            line.Points.Add(new Point(stroke.Points[0].X + 0.1, stroke.Points[0].Y));
        }

        return line;
    }

    private static Color? Read(string? color)
    {
        if (color is null || !color.StartsWith('#'))
        {
            return null;
        }

        var digits = color.Length == 4 ? string.Concat(color.Skip(1).Select(digit => $"{digit}{digit}")) : color[1..];
        return digits.Length == 6 && int.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value)
            ? ColorHelper.FromArgb(255, (byte)(value >> 16), (byte)(value >> 8), (byte)value)
            : null;
    }
}

using Cupcake.Core.Browsing.Text;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace Cupcake.App.Controls;

public sealed partial class SketchPad : UserControl
{
    private const double PadWidth = 640;
    private const double PadHeight = 360;
    private const string Paper = "#ffffff";
    private static readonly (string Name, string Value)[] Inks =
    [
        ("Black", "#000000"), ("Red", "#c50f1f"), ("Blue", "#0f6cbd"), ("Green", "#107c10"), ("Orange", "#ca5010"), ("Eraser", SketchStroke.Eraser),
    ];

    private static readonly double[] Widths = [1, 2, 4, 8, 12];
    private readonly List<SketchStroke> strokes = [];
    private readonly Action<string?> changed;
    private readonly Canvas canvas = new()
    {
        Width = PadWidth, Height = PadHeight, Background = new SolidColorBrush(Colors.White),
        Clip = new RectangleGeometry { Rect = new Windows.Foundation.Rect(0, 0, PadWidth, PadHeight) },
    };

    private readonly ComboBox ink = new() { Header = "Ink" };
    private readonly ComboBox width = new() { Header = "Stroke width" };
    private readonly Button undo = new() { Content = "Undo", VerticalAlignment = VerticalAlignment.Bottom, IsEnabled = false };
    private readonly Button clear = new() { Content = "Clear", VerticalAlignment = VerticalAlignment.Bottom, IsEnabled = false };
    private List<SketchPoint>? points;
    private Polyline? line;

    public SketchPad(Action<string?> changed)
    {
        this.changed = changed;
        IsTabStop = false;
        ink.ItemsSource = Inks.Select(choice => choice.Name).ToList();
        ink.SelectedIndex = 0;
        width.ItemsSource = Widths.Select(choice => $"{choice} pt").ToList();
        width.SelectedIndex = 2;
        AutomationProperties.SetAutomationId(canvas, "SketchCanvas");
        AutomationProperties.SetName(canvas, "Sketch");
        AutomationProperties.SetAutomationId(undo, "SketchUndo");
        AutomationProperties.SetAutomationId(clear, "SketchClear");
        undo.Click += (_, _) => Keep(strokes.Count - 1);
        clear.Click += (_, _) => Keep(0);
        canvas.PointerPressed += OnPressed;
        canvas.PointerMoved += OnMoved;
        canvas.PointerReleased += (_, e) =>
        {
            OnMoved(canvas, e);
            Finish(e);
        };
        canvas.ManipulationMode = ManipulationModes.None;
        canvas.PointerCaptureLost += (_, e) => Finish(e);
        Content = new StackPanel
        {
            Spacing = 12,
            Children =
            {
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { ink, width, undo, clear } },
                new Border
                {
                    BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Left,
                    BorderBrush = (Brush)Application.Current.Resources["ControlStrokeColorDefaultBrush"], Child = canvas,
                },
            },
        };
    }

    private void OnPressed(object sender, PointerRoutedEventArgs e)
    {
        if (points is not null || !e.GetCurrentPoint(canvas).IsInContact)
        {
            return;
        }

        canvas.CapturePointer(e.Pointer);
        points = [PointOf(e)];
        line = SketchView.LineFor(Current(), Colors.White);
        canvas.Children.Add(line);
        e.Handled = true;
    }

    private void OnMoved(object sender, PointerRoutedEventArgs e)
    {
        if (points is not null && line is not null)
        {
            foreach (var step in e.GetIntermediatePoints(canvas).Reverse())
            {
                points.Add(new SketchPoint(step.Position.X, step.Position.Y));
                line.Points.Add(step.Position);
            }

            e.Handled = true;
        }
    }

    private void Finish(PointerRoutedEventArgs e)
    {
        if (points is null)
        {
            return;
        }

        strokes.Add(Current());
        points = null;
        line = null;
        canvas.ReleasePointerCapture(e.Pointer);
        Update();
    }

    private SketchPoint PointOf(PointerRoutedEventArgs e)
    {
        var position = e.GetCurrentPoint(canvas).Position;
        return new SketchPoint(position.X, position.Y);
    }

    private SketchStroke Current() => new([.. points!], Inks[ink.SelectedIndex].Value, Widths[width.SelectedIndex]);

    private void Keep(int count)
    {
        while (strokes.Count > count)
        {
            strokes.RemoveAt(strokes.Count - 1);
            canvas.Children.RemoveAt(canvas.Children.Count - 1);
        }

        Update();
    }

    private void Update()
    {
        undo.IsEnabled = clear.IsEnabled = strokes.Count > 0;
        changed(strokes.Count == 0
            ? null
            : new SketchDrawing(PadWidth, PadHeight, [.. strokes], Paper).Write(DateTimeOffset.UtcNow));
    }
}

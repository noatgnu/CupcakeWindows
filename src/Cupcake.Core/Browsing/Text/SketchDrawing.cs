using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cupcake.Core.Browsing.Text;

public sealed record SketchPoint(double X, double Y);

public sealed record SketchStroke(IReadOnlyList<SketchPoint> Points, string Color, double Width)
{
    public const string Eraser = "eraser";
}

public sealed record SketchDrawing(double Width, double Height, IReadOnlyList<SketchStroke> Strokes, string? BackgroundColor)
{
    private const double MaximumSize = 20000;

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        NumberHandling = JsonNumberHandling.Strict,
    };

    public static SketchDrawing? Read(string json)
    {
        try
        {
            var node = JsonSerializer.Deserialize<Stored>(json, Options);
            return node is { Width: > 0 and <= MaximumSize, Height: > 0 and <= MaximumSize }
                ? new SketchDrawing(node.Width, node.Height, node.Strokes, node.BackgroundColor)
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public string Write(DateTimeOffset at) => JsonSerializer.Serialize(
        new { Width, Height, Strokes, BackgroundColor, Timestamp = at.ToUnixTimeMilliseconds() }, Options);

    private sealed class Stored
    {
        public required double Width { get; init; }

        public required double Height { get; init; }

        public required IReadOnlyList<SketchStroke> Strokes { get; init; }

        public string? BackgroundColor { get; init; }
    }
}

using System.Globalization;
using System.Text.Json;

namespace Cupcake.Core.Browsing.Text;

public sealed record Calculation(string Text, bool Scratched);

public static class CalculatorNotes
{
    public static RowList<Calculation> Read(string annotationType, string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            return document.RootElement.ValueKind == JsonValueKind.Array
                ?
                [
                    .. document.RootElement.EnumerateArray()
                        .Where(entry => entry.ValueKind == JsonValueKind.Object)
                        .Select(entry => new Calculation(
                            annotationType == "mcalculator" ? Molarity(entry) : Arithmetic(entry),
                            entry.TryGetProperty("scratched", out var scratched) && scratched.ValueKind == JsonValueKind.True)),
                ]
                : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static string Arithmetic(JsonElement entry)
    {
        var first = Compact(Number(entry, "inputPromptFirstValue") ?? 0);
        var second = Number(entry, "inputPromptSecondValue") ?? 0;
        var operation = Text(entry, "operation");
        var expression = second == 0 ? $"{operation}({first})" : $"{first} {Symbol(operation)} {Compact(second)}";
        return $"{expression} = {Compact(Number(entry, "result") ?? 0)}";
    }

    private static string Molarity(JsonElement entry)
    {
        var data = entry.TryGetProperty("data", out var values) && values.ValueKind == JsonValueKind.Object ? values : default;
        var operation = Text(entry, "operationType");
        var result = Fixed(Number(entry, "result"));
        var field = operation switch
        {
            "massFromVolumeAndConcentration" => "weight",
            "volumeFromMassAndConcentration" => "volume",
            "concentrationFromMassAndVolume" => "concentration",
            "volumeFromStockVolumeAndConcentration" => "stock",
            "dynamic" => Text(entry, "calculatedField"),
            _ => "",
        };
        var isDynamic = operation == "dynamic";
        var massName = isDynamic ? "Weight" : "Mass";
        return field switch
        {
            "weight" =>
                $"{massName} = Concentration × Volume × MW = {Measure("concentration")} × {Measure("volume")} × {Weight()} = {result} {Text(data, "weightUnit")}",
            "volume" =>
                $"Volume = {massName} / (Concentration × MW) = {Measure("weight")} / ({Measure("concentration")} × {Weight()}) = {result} {Text(data, "volumeUnit")}",
            "concentration" =>
                $"Concentration = {massName} / (Volume × MW) = {Measure("weight")} / ({Measure("volume")} × {Weight()}) = {result} {Text(data, "concentrationUnit")}",
            "molecularWeight" =>
                $"MW = Weight / (Concentration × Volume) = {Measure("weight")} / ({Measure("concentration")} × {Measure("volume")}) = {result} g/mol",
            "stock" =>
                $"Volume = (Stock Conc. × Stock Volume) / Target Conc. = ({Measure("stockConcentration")} × {Measure("stockVolume")}) / {Measure("targetConcentration")} = {result} {Text(data, "volumeUnit")}",
            _ => $"Result: {result}",
        };

        string Measure(string name) => $"{Fixed(Number(data, name))} {Text(data, name + "Unit")}".TrimEnd();

        string Weight() => $"{Fixed(Number(data, "molecularWeight"))} g/mol";
    }

    private static double? Number(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
            ? value.GetDouble()
            : null;

    private static string Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()!
            : "";

    private static string Fixed(double? value) => value?.ToString("F3", CultureInfo.InvariantCulture) ?? "-";

    private static string Compact(double value) => Math.Abs(value) is > 1e12 or (< 1e-10 and > 0)
        ? value.ToString("0.000000e+00", CultureInfo.InvariantCulture)
        : value.ToString(CultureInfo.InvariantCulture);

    internal static string Symbol(string operation) => operation switch
    {
        "-" => "\u2212",
        "*" => "×",
        "/" => "÷",
        _ => operation,
    };
}

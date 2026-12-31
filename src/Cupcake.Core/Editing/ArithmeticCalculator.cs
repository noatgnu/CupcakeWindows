using System.Globalization;
using System.Text.Json;
using Cupcake.Core.Browsing.Text;

namespace Cupcake.Core.Editing;

public enum MemoryKey
{
    Clear,
    Recall,
    Add,
    Subtract,
    Store,
}

public sealed class ArithmeticCalculator(TimeProvider clock)
{
    private const double LargestFactorial = 170;
    private readonly CalculationHistory history = new("calculator");
    private string first = "0";
    private string second = "";
    private string? operation;
    private double memory;

    public bool UsesDegrees { get; set; } = true;

    public string Problem { get; private set; } = "";

    public string Entry => operation is null || second.Length == 0 ? first : second;

    public string Pending => operation is null ? "" : $"{first} {CalculatorNotes.Symbol(operation)}";

    public bool HasMemory => memory != 0;

    public bool TakesFunctions => operation is null;

    public IReadOnlyList<Calculation> History => history.Shown;

    public string? Json => history.Json;

    private string Typed
    {
        get => operation is null ? first : second;
        set
        {
            if (operation is null)
            {
                first = value;
            }
            else
            {
                second = value;
            }
        }
    }

    public void Digit(int digit)
    {
        Problem = "";
        Typed = Typed is "" or "0" ? digit.ToString(CultureInfo.InvariantCulture) : Typed + digit.ToString(CultureInfo.InvariantCulture);
    }

    public void Point()
    {
        Problem = "";
        if (!Typed.Contains('.'))
        {
            Typed = Typed.Length == 0 ? "0." : Typed + ".";
        }
    }

    public void ChangeSign()
    {
        if (Typed is not ("" or "0"))
        {
            Typed = Typed.StartsWith('-') ? Typed[1..] : "-" + Typed;
        }
    }

    public void Operate(string next)
    {
        if (operation is null || second.Length == 0 || Solve())
        {
            Problem = "";
            operation = next;
        }
    }

    public void Equal()
    {
        if (operation is not null && second.Length > 0)
        {
            Solve();
        }
    }

    public void Apply(string function)
    {
        if (operation is not null)
        {
            return;
        }

        var value = Read(first);
        var result = function switch
        {
            "log2" => Math.Log2(value),
            "log10" => Math.Log10(value),
            "ln" => Math.Log(value),
            "sqrt" => Math.Sqrt(value),
            "abs" => Math.Abs(value),
            "sin" => Math.Sin(Angle(value)),
            "cos" => Math.Cos(Angle(value)),
            "tan" => Math.Tan(Angle(value)),
            "asin" => FromRadians(Math.Asin(value)),
            "acos" => FromRadians(Math.Acos(value)),
            "atan" => FromRadians(Math.Atan(value)),
            "exp" => Math.Exp(value),
            "factorial" => Factorial(value),
            "square" => value * value,
            "reciprocal" => 1 / value,
            _ => throw new ArgumentOutOfRangeException(nameof(function), function, null),
        };
        if (!double.IsFinite(result))
        {
            Problem = "Invalid operation or result";
            return;
        }

        Record(value, 0, function, result);
    }

    public void InsertPi()
    {
        if (operation is null)
        {
            first = Write(Math.PI);
        }
    }

    public void UseMemory(MemoryKey key)
    {
        switch (key)
        {
            case MemoryKey.Clear:
                memory = 0;
                break;
            case MemoryKey.Recall:
                Typed = Write(memory);
                break;
            case MemoryKey.Add:
                memory += Read(Entry);
                break;
            case MemoryKey.Subtract:
                memory -= Read(Entry);
                break;
            case MemoryKey.Store:
                memory = Read(Entry);
                break;
        }
    }

    public void Clear()
    {
        first = "0";
        second = "";
        operation = null;
        Problem = "";
    }

    public void ClearEntry() => Typed = operation is null ? "0" : "";

    public void Delete()
    {
        var shorter = Typed.Length > 1 ? Typed[..^1] : "";
        Typed = shorter is "" or "-" ? operation is null ? "0" : "" : shorter;
    }

    public void Remove(int index) => history.RemoveAt(index);

    private static double Read(string text) => double.Parse(text, CultureInfo.InvariantCulture);

    private static string Write(double value) => value.ToString(CultureInfo.InvariantCulture);

    private static double Factorial(double value)
    {
        if (value < 0 || value % 1 != 0 || value > LargestFactorial)
        {
            return double.NaN;
        }

        var result = 1.0;
        for (var factor = 2; factor <= value; factor++)
        {
            result *= factor;
        }

        return result;
    }

    private double Angle(double value) => UsesDegrees ? value * Math.PI / 180 : value;

    private double FromRadians(double value) => UsesDegrees ? value * 180 / Math.PI : value;

    private bool Solve()
    {
        var left = Read(first);
        var right = Read(second);
        var result = operation switch
        {
            "+" => left + right,
            "-" => left - right,
            "*" => left * right,
            "/" => left / right,
            "^" => Math.Pow(left, right),
            _ => double.NaN,
        };
        if (!double.IsFinite(result))
        {
            Problem = operation == "/" && right == 0 ? "Cannot divide by zero" : "Result is not a finite number";
            return false;
        }

        Record(left, right, operation!, result);
        return true;
    }

    private void Record(double left, double right, string used, double result)
    {
        Problem = "";
        first = Write(result);
        second = "";
        operation = null;
        history.Add(new Dictionary<string, object?>
        {
            ["inputPromptFirstValue"] = left,
            ["inputPromptSecondValue"] = right,
            ["operation"] = used,
            ["result"] = result,
        }, clock.GetUtcNow());
    }
}

internal sealed class CalculationHistory(string annotationType)
{
    private readonly List<Dictionary<string, object?>> entries = [];

    public IReadOnlyList<Calculation> Shown => Json is { } json ? CalculatorNotes.Read(annotationType, json) : [];

    public string? Json => entries.Count == 0 ? null : JsonSerializer.Serialize(entries, JsonSerializerOptions.Default);

    public void Add(Dictionary<string, object?> entry, DateTimeOffset at)
    {
        entry["id"] = Guid.NewGuid().ToString();
        entry["timestamp"] = at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        entries.Add(entry);
    }

    public void RemoveAt(int index) => entries.RemoveAt(index);
}

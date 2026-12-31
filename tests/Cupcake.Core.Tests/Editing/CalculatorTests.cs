using System.Text.Json;
using Cupcake.Core.Editing;
using Xunit;

namespace Cupcake.Core.Tests.Editing;

public sealed class CalculatorTests
{
    private readonly ArithmeticCalculator arithmetic = new(TimeProvider.System);
    private readonly MolarityCalculator molarity = new(TimeProvider.System);

    [Fact]
    public void KeysBuildAChainOfCalculations()
    {
        Type("12");
        arithmetic.Operate("+");
        Assert.Equal("12 +", arithmetic.Pending);
        Type("0.5");
        arithmetic.Operate("*");
        Type("4");
        arithmetic.Equal();

        Assert.Equal("50", arithmetic.Entry);
        Assert.Equal(["12 + 0.5 = 12.5", "12.5 × 4 = 50"], arithmetic.History.Select(entry => entry.Text));
        using var saved = JsonDocument.Parse(arithmetic.Json!);
        Assert.Equal(
            ["id", "inputPromptFirstValue", "inputPromptSecondValue", "operation", "result", "timestamp"],
            saved.RootElement[0].EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("sin", "30", 0.5)]
    [InlineData("acos", "0.5", 60)]
    [InlineData("log2", "8", 3)]
    [InlineData("factorial", "5", 120)]
    [InlineData("reciprocal", "4", 0.25)]
    public void FunctionsWorkOnTheTypedValue(string function, string typed, double expected)
    {
        Type(typed);
        arithmetic.Apply(function);
        Assert.Equal(expected, double.Parse(arithmetic.Entry, System.Globalization.CultureInfo.InvariantCulture), 10);
    }

    [Theory]
    [InlineData("factorial", "171")]
    [InlineData("factorial", "1.5")]
    [InlineData("reciprocal", "0")]
    [InlineData("ln", "0")]
    public void AFunctionThatHasNoAnswerIsNotRecorded(string function, string typed)
    {
        Type(typed);
        arithmetic.Apply(function);
        Assert.Equal("Invalid operation or result", arithmetic.Problem);
        Assert.Null(arithmetic.Json);
    }

    [Fact]
    public void DividingByZeroKeepsWhatWasTyped()
    {
        Type("7");
        arithmetic.Operate("/");
        Type("0");
        arithmetic.Equal();
        Assert.Equal(("Cannot divide by zero", "7 ÷", "0"), (arithmetic.Problem, arithmetic.Pending, arithmetic.Entry));
        arithmetic.Delete();
        Type("2");
        arithmetic.Equal();
        Assert.Equal(("", "3.5"), (arithmetic.Problem, arithmetic.Entry));
    }

    [Fact]
    public void MemoryAndHistoryCanBeCleared()
    {
        Type("9");
        arithmetic.UseMemory(MemoryKey.Store);
        arithmetic.UseMemory(MemoryKey.Add);
        arithmetic.Clear();
        arithmetic.UseMemory(MemoryKey.Recall);
        Assert.Equal("18", arithmetic.Entry);
        arithmetic.Apply("square");
        arithmetic.Remove(0);
        Assert.Null(arithmetic.Json);
    }

    [Fact]
    public void TheMissingMolarityValueIsWorkedOut()
    {
        molarity.SetValue(MolarityCalculator.Concentration, 10);
        molarity.SetValue(MolarityCalculator.Volume, 100);
        molarity.Calculate();
        Assert.Equal("Please fill at least 3 values to calculate the 4th", molarity.Problem);
        molarity.SetValue(MolarityCalculator.MolecularWeight, 58.44);
        molarity.Calculate();

        Assert.Equal(58.44, molarity.ValueOf(MolarityCalculator.Weight)!.Value, 6);
        Assert.Equal(
            "Weight = Concentration × Volume × MW = 10.000 mM × 100.000 mL × 58.440 g/mol = 58.440 mg", Assert.Single(molarity.History).Text);
        molarity.Calculate();
        Assert.Equal("All fields are filled. Please clear one field to calculate", molarity.Problem);
    }

    [Fact]
    public void EveryMolarityModeSolvesForItsOwnUnit()
    {
        Solve("massFromVolumeAndConcentration", (MolarityCalculator.Concentration, 1), (MolarityCalculator.Volume, 1000), (MolarityCalculator.MolecularWeight, 100));
        Solve("volumeFromMassAndConcentration", (MolarityCalculator.Weight, 100), (MolarityCalculator.Concentration, 1), (MolarityCalculator.MolecularWeight, 100));
        Solve("concentrationFromMassAndVolume", (MolarityCalculator.Weight, 100), (MolarityCalculator.Volume, 1000), (MolarityCalculator.MolecularWeight, 100));
        Solve("volumeFromStockVolumeAndConcentration", (MolarityCalculator.StockConcentration, 10), (MolarityCalculator.TargetConcentration, 2), (MolarityCalculator.StockVolume, 5));

        using var saved = JsonDocument.Parse(molarity.Json!);
        double[] expected = [100, 1000, 1, 25];
        Assert.Equal(expected.Length, saved.RootElement.GetArrayLength());
        Assert.All(expected.Index(), item => Assert.Equal(item.Item, saved.RootElement[item.Index].GetProperty("result").GetDouble(), 6));
        Assert.EndsWith("= 25.000 mL", molarity.History[3].Text, StringComparison.Ordinal);
    }

    private void Solve(string mode, params (string Quantity, double Value)[] inputs)
    {
        molarity.Mode = MolarityCalculator.Modes.Single(candidate => candidate.Id == mode);
        molarity.Clear();
        foreach (var (quantity, value) in inputs)
        {
            molarity.SetValue(quantity, value);
        }

        molarity.Calculate();
        Assert.Equal("", molarity.Problem);
    }

    private void Type(string keys)
    {
        foreach (var key in keys)
        {
            if (key == '.')
            {
                arithmetic.Point();
            }
            else
            {
                arithmetic.Digit(key - '0');
            }
        }
    }
}

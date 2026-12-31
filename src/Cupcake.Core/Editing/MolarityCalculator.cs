using Cupcake.Core.Browsing.Text;

namespace Cupcake.Core.Editing;

public sealed record MolarityMode(string Id, string Label, IReadOnlyList<string> Inputs, string ResultUnit);

public sealed record MolarityQuantity(string Id, string Label, IReadOnlyList<string> Units);

public sealed class MolarityCalculator
{
    public const string Concentration = "concentration";
    public const string Volume = "volume";
    public const string Weight = "weight";
    public const string MolecularWeight = "molecularWeight";
    public const string StockConcentration = "stockConcentration";
    public const string TargetConcentration = "targetConcentration";
    public const string StockVolume = "stockVolume";
    private const string Missing = "Please fill all required fields";
    private static readonly string[] Masses = ["ng", "μg", "mg", "g", "kg"];
    private static readonly string[] Volumes = ["nL", "μL", "mL", "L"];
    private static readonly string[] Molarities = ["nM", "μM", "mM", "M"];
    private readonly CalculationHistory history = new("mcalculator");
    private readonly TimeProvider clock;
    private readonly Dictionary<string, double?> values;
    private readonly Dictionary<string, string> units;

    public MolarityCalculator(TimeProvider clock)
    {
        this.clock = clock;
        values = Quantities.ToDictionary(quantity => quantity.Id, _ => (double?)null);
        units = Quantities.Where(quantity => quantity.Units.Count > 0).ToDictionary(quantity => quantity.Id, quantity => quantity.Units[2]);
    }

    public static IReadOnlyList<MolarityQuantity> Quantities { get; } =
    [
        new(Concentration, "Concentration", Molarities),
        new(Volume, "Volume", Volumes),
        new(MolecularWeight, "Molecular weight (g/mol)", []),
        new(Weight, "Weight", Masses),
        new(StockConcentration, "Stock concentration", Molarities),
        new(TargetConcentration, "Target concentration", Molarities),
        new(StockVolume, "Stock volume", Volumes),
    ];

    public static IReadOnlyList<MolarityMode> Modes { get; } =
    [
        new("dynamic", "Fill any 3 of 4, the 4th is calculated", [Concentration, Volume, MolecularWeight, Weight], ""),
        new("massFromVolumeAndConcentration", "Mass from volume and concentration", [Concentration, Volume, MolecularWeight], Weight),
        new("volumeFromMassAndConcentration", "Volume from mass and concentration", [Weight, Concentration, MolecularWeight], Volume),
        new("concentrationFromMassAndVolume", "Concentration from mass and volume", [Weight, Volume, MolecularWeight], Concentration),
        new(
            "volumeFromStockVolumeAndConcentration",
            "Dilution, from stock to target",
            [StockConcentration, TargetConcentration, StockVolume],
            Volume),
    ];

    public MolarityMode Mode { get; set; } = Modes[0];

    public string Problem { get; private set; } = "";

    public IReadOnlyList<Calculation> History => history.Shown;

    public string? Json => history.Json;

    public double? ValueOf(string quantity) => values[quantity];

    public void SetValue(string quantity, double? value) => values[quantity] = value;

    public string UnitOf(string quantity) => units[quantity];

    public void SetUnit(string quantity, string unit) => units[quantity] = unit;

    public void Remove(int index) => history.RemoveAt(index);

    public void Clear()
    {
        Problem = "";
        foreach (var quantity in Quantities)
        {
            values[quantity.Id] = null;
        }
    }

    public void Calculate()
    {
        Problem = "";
        var isDynamic = Mode.ResultUnit.Length == 0;
        var empty = Mode.Inputs.Where(input => values[input] is null).ToList();
        if (isDynamic ? empty.Count != 1 : empty.Count > 0)
        {
            Problem = !isDynamic ? Missing
                : empty.Count == 0 ? "All fields are filled. Please clear one field to calculate"
                : "Please fill at least 3 values to calculate the 4th";
            return;
        }

        var target = isDynamic ? empty[0] : Mode.ResultUnit;
        var solved = target switch
        {
            Weight => Base(Concentration) * Base(Volume) * Base(MolecularWeight),
            Volume when Mode.Inputs.Contains(StockVolume) => Base(StockConcentration) * Base(StockVolume) / Base(TargetConcentration),
            Volume => Base(Weight) / (Base(Concentration) * Base(MolecularWeight)),
            Concentration => Base(Weight) / (Base(Volume) * Base(MolecularWeight)),
            _ => Base(Weight) / (Base(Concentration) * Base(Volume)),
        };
        var result = solved / FactorOf(target);
        if (!double.IsFinite(result))
        {
            Problem = "Calculation error";
            return;
        }

        if (isDynamic)
        {
            values[target] = result;
        }

        var data = new Dictionary<string, object?>();
        foreach (var input in Mode.Inputs)
        {
            data[input] = values[input];
            if (units.TryGetValue(input, out var unit))
            {
                data[input + "Unit"] = unit;
            }
        }

        if (!isDynamic)
        {
            data[target + "Unit"] = units[target];
        }

        var entry = new Dictionary<string, object?> { ["data"] = data, ["operationType"] = Mode.Id, ["result"] = result };
        if (isDynamic)
        {
            entry["calculatedField"] = target;
        }

        history.Add(entry, clock.GetUtcNow());
    }

    private double Base(string quantity) => values[quantity]!.Value * FactorOf(quantity);

    private double FactorOf(string quantity) => units.GetValueOrDefault(quantity) switch
    {
        "ng" or "nL" or "nM" => 1e-9,
        "μg" or "μL" or "μM" => 1e-6,
        "mg" or "mL" or "mM" => 1e-3,
        "kg" => 1e3,
        _ => 1,
    };
}

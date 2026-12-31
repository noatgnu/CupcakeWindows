using System.Text.RegularExpressions;
using Cupcake.Core.Browsing;

namespace Cupcake.Core.Metadata;

public sealed record SdrfKey(string Key, string Label)
{
    public RowList<string> Options { get; init; } = [];
}

public static partial class SdrfSyntax
{
    public const string Name = "NT";
    public const string Accession = "AC";
    public const string Formula = "CF";
    public const string Mass = "MM";
    public const string ModificationType = "MT";
    public const string Position = "PP";
    public const string Target = "TA";

    public static RowList<string> Positions { get; } = ["Anywhere", "Protein N-term", "Protein C-term", "Any N-term", "Any C-term"];

    public static RowList<SdrfKey> Modification { get; } =
    [
        new(Name, "Name of Term"), new(Accession, "Accession"), new(Formula, "Chemical Formula"),
        new(ModificationType, "Modification Type") { Options = ["Fixed", "Variable", "Annotated"] },
        new(Position, "Position in Polypeptide") { Options = Positions },
        new(Target, "Target Amino Acid"), new(Mass, "Monoisotopic Mass"), new("TS", "Target Site"),
    ];

    public static RowList<SdrfKey> Cleavage { get; } = [new(Name, "Name of Term"), new(Accession, "Accession"), new("CS", "Cleavage Site")];

    public static RowList<SdrfKey> SpikedCompound { get; } =
    [
        new("SP", "Spiked Compound"), new("CT", "Compound Type"), new("QY", "Quantity"), new("PS", "Purity Score"), new(Accession, "Accession"),
        new("CN", "Compound Name"), new("CV", "Compound Vendor"), new("CS", "Compound Solvent"), new(Formula, "Compound Formula"),
    ];

    public static RowList<SdrfKey>? KeysFor(string name, string type) =>
        Is(name, type, "comment[modification parameters]") ? Modification
        : Is(name, type, "comment[cleavage agent details]") ? Cleavage
        : Is(name, type, "characteristics[spiked compound]") ? SpikedCompound
        : null;

    public static bool IsAge(string name, string type) => Is(name, type, "characteristics[age]");

    public static IReadOnlyDictionary<string, string> Parse(string value, RowList<SdrfKey> keys)
    {
        var fields = new Dictionary<string, string>();
        foreach (var pair in value.Split(';').Select(part => part.Split('=', 2, StringSplitOptions.TrimEntries)).Where(pair => pair.Length == 2))
        {
            if (keys.Any(key => key.Key == pair[0]))
            {
                fields[pair[0]] = pair[1];
            }
        }

        return fields;
    }

    public static string Format(RowList<SdrfKey> keys, Func<string, string> value) => string.Join(
        ';', keys.Select(key => (key.Key, Value: value(key.Key))).Where(pair => pair.Value.Length > 0).Select(pair => $"{pair.Key}={pair.Value}"));

    public static (int Years, int Months, int Days)? ParseAge(string value) =>
        Age().Match(value) is { Success: true } match
        && int.TryParse(match.Groups[1].Value, out var years)
        && int.TryParse(match.Groups[2].Value, out var months)
        && int.TryParse(match.Groups[3].Value, out var days)
            ? (years, months, days)
            : null;

    private static bool Is(string name, string type, string expected) =>
        name.Equals(expected, StringComparison.OrdinalIgnoreCase) || type.Equals(expected, StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex("^([0-9]+)Y([0-9]+)M([0-9]+)D$")]
    private static partial Regex Age();
}

namespace Cupcake.Core.Metadata;

internal sealed class TermVerdicts
{
    private readonly HashSet<(string Ontologies, string Value)> missing = [];
    private readonly HashSet<(string Ontologies, string Value)> known = [];

    public string? ProblemWith(ColumnRules rules, string value)
    {
        lock (known)
        {
            return missing.Contains(KeyOf(rules, value)) ? $"Not found in {NameOf(rules)} ontology" : null;
        }
    }

    public bool Has(ColumnRules rules, string value)
    {
        lock (known)
        {
            return known.Contains(KeyOf(rules, value));
        }
    }

    public void Add(ColumnRules rules, string value, bool isFound)
    {
        lock (known)
        {
            known.Add(KeyOf(rules, value));
            if (!isFound)
            {
                missing.Add(KeyOf(rules, value));
            }
        }
    }

    private static string NameOf(ColumnRules rules) => string.Join('/', rules.Ontologies);

    private static (string Ontologies, string Value) KeyOf(ColumnRules rules, string value) => (NameOf(rules), value.Trim().ToUpperInvariant());
}

namespace Cupcake.Core.Reference;

public enum OntologyMatch
{
    Contains,
    StartsWith,
}

public sealed record OntologySource(string Database, string? Kind = null);

public static class OntologySearch
{
    public const int MinimumLength = 2;
    public const int ShownPerDatabase = 25;
    private const char Separator = '\n';

    internal static string NameOf(OntologyMatch match) => match == OntologyMatch.StartsWith ? "startswith" : "contains";

    internal static string TextOf(IEnumerable<string?> fields) =>
        string.Concat(fields.Where(field => field is not null).Select(field => $"{Separator}{Folded(field!)}"));

    internal static string PatternFor(string text, OntologyMatch match) =>
        match == OntologyMatch.StartsWith ? $"{Separator}{Folded(text)}" : Folded(text);

    private static string Folded(string text) => text.ReplaceLineEndings(" ").ToLowerInvariant();
}

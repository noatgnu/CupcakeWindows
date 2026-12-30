using System.Text.RegularExpressions;
using Cupcake.Core.Notebooks.Entities;

namespace Cupcake.Core.Browsing.Text;

public sealed record StepReagentUse(CachedStepReagent Use, CachedReagent Reagent)
{
    public double ScaledQuantity => Use.Scalable ? Use.Quantity * Use.ScalableFactor : Use.Quantity;
}

public static partial class StepText
{
    public const string MissingReagent = "Missing reagent";

    public static RichText Render(string? description, IReadOnlyList<StepReagentUse> reagents)
    {
        var text = HtmlReader.Read(description);
        return new RichText([
            .. text.Paragraphs.Select(paragraph => paragraph with { Runs = [.. paragraph.Runs.SelectMany(run => Resolve(run, reagents))] }),
        ]);
    }

    public static bool HasMissingReagents(RichText text) =>
        text.Paragraphs.Any(paragraph => paragraph.Runs.Any(run => run.Token == TokenKind.Missing));

    [GeneratedRegex(
        "%([0-9]+|[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})\\.(scaled_quantity|quantity|name|unit)%",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Tokens();

    private static IEnumerable<RichRun> Resolve(RichRun run, IReadOnlyList<StepReagentUse> reagents)
    {
        var position = 0;
        foreach (Match match in Tokens().Matches(run.Text))
        {
            if (match.Index > position)
            {
                yield return run with { Text = run.Text[position..match.Index] };
            }

            var (text, kind) = Value(match.Groups[1].Value, match.Groups[2].Value.ToLowerInvariant(), reagents);
            yield return run with { Text = text, Token = kind };
            position = match.Index + match.Length;
        }

        if (position < run.Text.Length)
        {
            yield return run with { Text = run.Text[position..] };
        }
    }

    private static (string Text, TokenKind Kind) Value(string id, string field, IReadOnlyList<StepReagentUse> reagents)
    {
        var found = Guid.TryParse(id, out var clientId)
            ? reagents.FirstOrDefault(reagent => reagent.Use.ClientId == clientId)
            : long.TryParse(id, out var serverId) ? reagents.FirstOrDefault(reagent => reagent.Use.ServerId == serverId) : null;
        return (found, field) switch
        {
            (null, _) => (MissingReagent, TokenKind.Missing),
            (_, "quantity") => (Quantities.Format(found.Use.Quantity), TokenKind.Quantity),
            (_, "scaled_quantity") => (Quantities.Format(found.ScaledQuantity), TokenKind.ScaledQuantity),
            (_, "name") => (found.Reagent.Name, TokenKind.Name),
            _ => (found.Reagent.Unit, TokenKind.Unit),
        };
    }
}

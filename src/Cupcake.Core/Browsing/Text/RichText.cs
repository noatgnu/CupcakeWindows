namespace Cupcake.Core.Browsing.Text;

[Flags]
public enum RunStyles
{
    None = 0,
    Bold = 1,
    Italic = 2,
    Underline = 4,
    Strikethrough = 8,
    Subscript = 16,
    Superscript = 32,
}

public enum TokenKind
{
    None,
    Quantity,
    ScaledQuantity,
    Name,
    Unit,
    Missing,
}

public sealed record RichRun(string Text, RunStyles Styles = RunStyles.None, string? Link = null, TokenKind Token = TokenKind.None)
{
    private const string Plain = "0123456789+-=()";
    private const string Lowered = "₀₁₂₃₄₅₆₇₈₉₊₋₌₍₎";
    private const string Raised = "⁰¹²³⁴⁵⁶⁷⁸⁹⁺⁻⁼⁽⁾";

    public string DisplayText =>
        Styles.HasFlag(RunStyles.Subscript) ? Shift(Lowered)
        : Styles.HasFlag(RunStyles.Superscript) ? Shift(Raised)
        : Text;

    private string Shift(string shifted) => string.Concat(
        Text.Replace('\u2212', '-').Select(character => Plain.IndexOf(character) is >= 0 and var index ? shifted[index] : character));
}

public sealed record RichParagraph(RowList<RichRun> Runs, int Indent = 0, string Marker = "", bool IsHeading = false)
{
    public string PlainText => Marker + string.Concat(Runs.Select(run => run.DisplayText));
}

public sealed record RichText(RowList<RichParagraph> Paragraphs)
{
    public static RichText Empty { get; } = new([]);

    public bool IsEmpty => Paragraphs.Count == 0;

    public string PlainText => string.Join('\n', Paragraphs.Select(paragraph => paragraph.PlainText));

    public string SingleLine => string.Join(' ', Paragraphs.Select(paragraph => paragraph.PlainText));
}

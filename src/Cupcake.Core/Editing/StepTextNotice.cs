namespace Cupcake.Core.Editing;

internal static class StepTextNotice
{
    private static readonly string[] Unsupported = ["<img", "<table", "<video", "<iframe"];

    public static string For(string? html) =>
        Unsupported.Any(tag => html?.Contains(tag, StringComparison.OrdinalIgnoreCase) == true)
            ? "This text has pictures or tables that Cupcake can't edit here. Changing the text removes them."
            : "";
}

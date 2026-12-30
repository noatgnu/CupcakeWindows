using System.Text.RegularExpressions;

namespace Cupcake.Core.Browsing.Text;

public static partial class Transcripts
{
    public static string PlainText(string? transcript)
    {
        if (string.IsNullOrWhiteSpace(transcript))
        {
            return "";
        }

        if (!transcript.TrimStart().StartsWith("WEBVTT", StringComparison.Ordinal))
        {
            return transcript.Trim();
        }

        var lines = transcript.ReplaceLineEndings("\n").Split('\n').Select(line => line.Trim()).ToList();
        return string.Join('\n', lines.Where((line, index) =>
            line.Length > 0
            && !line.StartsWith("WEBVTT", StringComparison.Ordinal)
            && !line.Contains("-->", StringComparison.Ordinal)
            && !(CueNumber().IsMatch(line) && index + 1 < lines.Count && lines[index + 1].Contains("-->", StringComparison.Ordinal))));
    }

    [GeneratedRegex("^[0-9]+$")]
    private static partial Regex CueNumber();
}

using Cupcake.Core.Notebooks.Entities;

namespace Cupcake.Core.Browsing;

public enum BadgeTone
{
    Neutral,
    Good,
    Caution,
    Critical,
}

public sealed record Badge(string Text, BadgeTone Tone = BadgeTone.Neutral)
{
    public static Badge Missing { get; } = new("Missing from server", BadgeTone.Caution);

    internal static IEnumerable<Badge> For(ITrackedResource row) => row.MissingSince is null ? [] : [Missing];
}

namespace Cupcake.Core.Networking.Instruments;

public enum WarrantyState
{
    None,
    Active,
    EndingSoon,
    Expired,
}

public static class Warranty
{
    private const int EndingSoonDays = 60;

    public static WarrantyState StateOn(DateOnly today, string? endDate)
    {
        if (!DateOnly.TryParseExact(endDate, "yyyy-MM-dd", out var end))
        {
            return WarrantyState.None;
        }

        if (end < today)
        {
            return WarrantyState.Expired;
        }

        return end <= today.AddDays(EndingSoonDays) ? WarrantyState.EndingSoon : WarrantyState.Active;
    }
}

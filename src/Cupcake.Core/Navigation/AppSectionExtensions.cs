namespace Cupcake.Core.Navigation;

public static class AppSectionExtensions
{
    public static string Label(this AppSection section) => section switch
    {
        AppSection.Protocols => "Protocols",
        AppSection.Sessions => "Sessions",
        AppSection.Jobs => "Jobs",
        AppSection.Inventory => "Inventory",
        AppSection.Notifications => "Notifications",
        AppSection.Settings => "Settings",
        _ => throw new ArgumentOutOfRangeException(nameof(section), section, null),
    };
}

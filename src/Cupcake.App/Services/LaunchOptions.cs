using Cupcake.Core.Storage;

namespace Cupcake.App.Services;

public static class LaunchOptions
{
    private const string DataRootOption = "--data-root";
    private const string ReleaseOption = "--reference-release";
    private const string QuietOption = "--no-reference-prompt";

    public static LocalDataPaths DataPaths(IReadOnlyList<string> arguments) =>
        ValueOf(arguments, DataRootOption) is { } root ? new LocalDataPaths(root) : LocalDataPaths.ForCurrentUser();

    public static Uri? ReferenceRelease(IReadOnlyList<string> arguments) =>
        Uri.TryCreate(ValueOf(arguments, ReleaseOption), UriKind.Absolute, out var address) ? address : null;

    public static bool OffersReferenceData(IReadOnlyList<string> arguments) => !arguments.Contains(QuietOption);

    private static string? ValueOf(IReadOnlyList<string> arguments, string option)
    {
        for (var index = 0; index < arguments.Count - 1; index++)
        {
            if (arguments[index] == option)
            {
                return arguments[index + 1];
            }
        }

        return null;
    }
}

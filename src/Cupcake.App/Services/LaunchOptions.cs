using Cupcake.Core.Storage;

namespace Cupcake.App.Services;

public static class LaunchOptions
{
    private const string DataRootOption = "--data-root";

    public static LocalDataPaths DataPaths(IReadOnlyList<string> arguments)
    {
        for (var index = 0; index < arguments.Count - 1; index++)
        {
            if (arguments[index] == DataRootOption)
            {
                return new LocalDataPaths(arguments[index + 1]);
            }
        }

        return LocalDataPaths.ForCurrentUser();
    }
}

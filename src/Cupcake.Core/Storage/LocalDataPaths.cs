using System.Globalization;

namespace Cupcake.Core.Storage;

public sealed class LocalDataPaths
{
    private const string ApplicationDirectoryName = "Cupcake";

    public LocalDataPaths(string rootDirectory)
    {
        if (!Path.IsPathFullyQualified(rootDirectory))
        {
            throw new ArgumentException("The local data root must be an absolute path.", nameof(rootDirectory));
        }

        RootDirectory = Path.GetFullPath(rootDirectory);
    }

    public string RootDirectory { get; }

    public string InstancesFile => Path.Combine(RootDirectory, "instances.json");

    public string PreferencesFile => Path.Combine(RootDirectory, "preferences.json");

    public string SdrfDocumentsDirectory => Path.Combine(RootDirectory, "SdrfDocuments");

    public string DownloadsDirectory => Path.Combine(RootDirectory, "Downloads");

    public string ReferenceDatabaseFile => Path.Combine(RootDirectory, "ReferenceData", "Reference.db");

    public string ModelsDirectory => Path.Combine(RootDirectory, "Models");

    public string StagingDirectory => Path.Combine(RootDirectory, "Staging");

    public NotebookPaths StandaloneNotebook => Notebook("Standalone");

    public NotebookPaths TutorialNotebook => Notebook("Tutorial");

    private string NotebooksDirectory => Path.Combine(RootDirectory, "Notebooks");

    public static LocalDataPaths ForCurrentUser()
    {
        var localApplicationData = Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.DoNotVerify);
        if (string.IsNullOrEmpty(localApplicationData))
        {
            throw new InvalidOperationException("The local application data folder is unavailable.");
        }

        return new LocalDataPaths(Path.Combine(localApplicationData, ApplicationDirectoryName));
    }

    public NotebookPaths ServerNotebook(Guid instanceId, long userId) =>
        Notebook("Servers", RequireId(instanceId), "Users", RequireUserId(userId));

    public NotebookPaths RestoredNotebook(Guid notebookId) => Notebook("Restored", RequireId(notebookId));

    private static string RequireId(Guid id) =>
        id == Guid.Empty ? throw new ArgumentException("A notebook needs a non-empty identifier.", nameof(id)) : id.ToString("D");

    private static string RequireUserId(long id) =>
        id <= 0
            ? throw new ArgumentOutOfRangeException(nameof(id), "A server notebook needs a positive user identifier.")
            : id.ToString(CultureInfo.InvariantCulture);

    private NotebookPaths Notebook(params string[] segments) =>
        new(Path.Combine([NotebooksDirectory, .. segments]));
}

using Cupcake.Core.Auth;
using Cupcake.Core.Metadata.Documents;
using Cupcake.Core.Reference;
using Cupcake.Core.Storage;

namespace Cupcake.Core.Notebooks;

public sealed class NotebookLibrary(LocalDataPaths paths)
{
    private const string DiscardedSuffix = ".discarded";

    public ViewPreferences Preferences { get; } = new(paths.PreferencesFile);

    public SdrfDocuments Documents { get; } = new(paths.SdrfDocumentsDirectory);

    public ReferenceStore Reference { get; } = new(paths.ReferenceDatabaseFile, TimeProvider.System);

    public Notebook OpenStandalone() => Notebook.Open(paths.StandaloneNotebook);

    public bool HasStandaloneNotebook => File.Exists(paths.StandaloneNotebook.DatabaseFile);

    public Notebook OpenServer(AccountKey account) => Notebook.Open(PathsFor(account));

    public bool HasServerNotebook(AccountKey account) => Directory.Exists(PathsFor(account).Directory);

    public bool HasUnsentChanges(AccountKey account)
    {
        var file = PathsFor(account).DatabaseFile;
        return File.Exists(file) && Notebook.HasUnsentChanges(file);
    }

    public void DiscardServer(AccountKey account)
    {
        var directory = PathsFor(account).Directory;
        var discarded = directory + DiscardedSuffix;
        DeleteIfPresent(discarded);
        if (Directory.Exists(directory))
        {
            Directory.Move(directory, discarded);
            DeleteIfPresent(discarded);
        }
    }

    private static void DeleteIfPresent(string directory)
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private NotebookPaths PathsFor(AccountKey account) => paths.ServerNotebook(account.InstanceId, account.UserId);
}

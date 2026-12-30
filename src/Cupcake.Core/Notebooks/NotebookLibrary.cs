using Cupcake.Core.Auth;
using Cupcake.Core.Storage;

namespace Cupcake.Core.Notebooks;

public sealed class NotebookLibrary(LocalDataPaths paths)
{
    public Notebook OpenStandalone() => Notebook.Open(paths.StandaloneNotebook);

    public bool HasStandaloneNotebook => File.Exists(paths.StandaloneNotebook.DatabaseFile);

    public Notebook OpenServer(AccountKey account) => Notebook.Open(PathsFor(account));

    public bool HasServerNotebook(AccountKey account) => Directory.Exists(PathsFor(account).Directory);

    public void DiscardServer(AccountKey account)
    {
        var directory = PathsFor(account).Directory;
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private NotebookPaths PathsFor(AccountKey account) => paths.ServerNotebook(account.InstanceId, account.UserId);
}

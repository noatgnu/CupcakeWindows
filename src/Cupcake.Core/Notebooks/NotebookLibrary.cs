using Cupcake.Core.Storage;

namespace Cupcake.Core.Notebooks;

public sealed class NotebookLibrary(LocalDataPaths paths)
{
    public Notebook OpenStandalone() => Notebook.Open(paths.StandaloneNotebook);

    public Notebook OpenServer(Guid instanceId) => Notebook.Open(paths.ServerNotebook(instanceId));

    public void DiscardServer(Guid instanceId)
    {
        var directory = paths.ServerNotebook(instanceId).Directory;
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}

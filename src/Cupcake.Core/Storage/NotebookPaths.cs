namespace Cupcake.Core.Storage;

public sealed record NotebookPaths
{
    internal NotebookPaths(string directory)
    {
        Directory = directory;
    }

    public string Directory { get; }

    public string DatabaseFile => Path.Combine(Directory, "Notebook.db");

    public string AttachmentsDirectory => Path.Combine(Directory, "Attachments");

    public string MediaDirectory => Path.Combine(Directory, "Media");
}

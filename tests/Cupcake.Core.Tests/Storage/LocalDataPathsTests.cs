using Cupcake.Core.Storage;
using Xunit;

namespace Cupcake.Core.Tests.Storage;

public sealed class LocalDataPathsTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "CupcakePathTests");
    private readonly LocalDataPaths paths = new(Root);

    [Fact]
    public void CurrentUserRootIsUnderLocalApplicationData()
    {
        var expected = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify),
            "Cupcake");

        Assert.Equal(expected, LocalDataPaths.ForCurrentUser().RootDirectory);
    }

    [Fact]
    public void EveryLocationIsDistinctAndInsideTheRoot()
    {
        var id = Guid.NewGuid();
        string[] locations =
        [
            paths.InstancesFile,
            paths.SdrfDocumentsDirectory,
            paths.DownloadsDirectory,
            paths.ReferenceDatabaseFile,
            paths.ModelsDirectory,
            paths.StagingDirectory,
            paths.StandaloneNotebook.Directory,
            paths.TutorialNotebook.Directory,
            paths.ServerNotebook(id).Directory,
            paths.RestoredNotebook(id).Directory,
        ];

        Assert.All(locations, location => Assert.StartsWith(Root + Path.DirectorySeparatorChar, location));
        Assert.Equal(locations.Length, locations.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void ServersNeverShareADatabaseOrAttachments()
    {
        var first = paths.ServerNotebook(Guid.NewGuid());
        var second = paths.ServerNotebook(Guid.NewGuid());

        Assert.NotEqual(first.DatabaseFile, second.DatabaseFile);
        Assert.NotEqual(first.AttachmentsDirectory, second.AttachmentsDirectory);
    }

    [Fact]
    public void NotebookFilesStayInsideTheNotebookDirectory()
    {
        var notebook = paths.StandaloneNotebook;

        Assert.Equal(notebook.Directory, Path.GetDirectoryName(notebook.DatabaseFile));
        Assert.Equal(notebook.Directory, Path.GetDirectoryName(notebook.AttachmentsDirectory));
    }

    [Fact]
    public void EmptyIdentifiersAreRejected()
    {
        Assert.Throws<ArgumentException>(() => paths.ServerNotebook(Guid.Empty));
        Assert.Throws<ArgumentException>(() => paths.RestoredNotebook(Guid.Empty));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Cupcake")]
    public void RelativeRootsAreRejected(string root)
    {
        Assert.Throws<ArgumentException>(() => new LocalDataPaths(root));
    }
}

using Cupcake.Core.Reference;
using Cupcake.Core.Storage;
using Cupcake.Core.Tests.Browsing;
using Xunit;

namespace Cupcake.Core.Tests.Reference;

public sealed class ReferenceHarness : IDisposable
{
    public static readonly DateTimeOffset Now = new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);
    private readonly string directory = Directory.CreateTempSubdirectory("cupcake-tests-").FullName;

    public ReferenceHarness()
    {
        Paths = new LocalDataPaths(directory);
        Store = Open();
        Loader = new ReferenceLoader(new ReferenceRelease(Files.Client, new Uri(ReferenceFiles.Address)), Store, Paths.StagingDirectory);
    }

    public ReferenceFiles Files { get; } = new();

    public LocalDataPaths Paths { get; }

    public ReferenceStore Store { get; }

    public ReferenceLoader Loader { get; }

    public ViewPreferences Preferences => new(Paths.PreferencesFile);

    public ReferenceStore Open() => new(Paths.ReferenceDatabaseFile, new FixedClock(Now));

    public async Task LoadAsync(params string[] names)
    {
        var tables = await Loader.TablesAsync(TestContext.Current.CancellationToken);
        Assert.Empty(await Loader.RunAsync([.. tables.Where(table => names.Contains(table.Name))]));
    }

    public void Dispose()
    {
        Store.Close();
        Directory.Delete(directory, recursive: true);
    }
}

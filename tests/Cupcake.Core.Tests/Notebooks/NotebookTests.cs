using System.Collections;
using System.Text.Json;
using Cupcake.Core.Auth;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Storage;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Cupcake.Core.Tests.Notebooks;

public sealed class NotebookTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("cupcake-tests-").FullName;
    private readonly LocalDataPaths paths;
    private readonly NotebookLibrary library;

    public NotebookTests()
    {
        paths = new LocalDataPaths(directory);
        library = new NotebookLibrary(paths);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(directory, recursive: true);
    }

    [Fact]
    public void TheMigrationsMatchTheEntities()
    {
        using var context = library.OpenStandalone().CreateContext();

        Assert.False(context.Database.HasPendingModelChanges());
        Assert.Equal(40, context.Model.GetEntityTypes().Count());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AClosedNotebookCanBeDeleted(bool reopens)
    {
        var notebook = library.OpenStandalone();
        AddProject(notebook);
        if (reopens)
        {
            notebook.Close();
            notebook = library.OpenStandalone();
        }

        using (var context = notebook.CreateContext())
        {
            Assert.Null(context.Projects.Single(project => project.ProjectName == "Kinases").ServerId);
            context.SaveChanges();
        }

        notebook.Close();

        using (File.Open(notebook.Paths.DatabaseFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
        }

        Directory.Delete(notebook.Paths.Directory, recursive: true);
    }

    [Fact]
    public void EveryFieldOfEveryEntitySurvivesAReload()
    {
        var notebook = library.OpenStandalone();
        var saved = new List<(object Row, object[] Key)>();
        using (var context = notebook.CreateContext())
        {
            foreach (var type in context.Model.GetEntityTypes())
            {
                var row = Sample(type.ClrType, type.GetNavigations().Select(navigation => navigation.Name).ToHashSet());
                foreach (var foreignKey in type.GetForeignKeys())
                {
                    foreignKey.Properties[0].PropertyInfo!.SetValue(row, null);
                }

                context.Add(row);
                saved.Add((row, [.. type.FindPrimaryKey()!.Properties.Select(property => property.PropertyInfo!.GetValue(row)!)]));
            }

            context.SaveChanges();
        }

        using var reloaded = notebook.CreateContext();
        Assert.All(saved, item => Assert.Equal(
            JsonSerializer.Serialize(item.Row),
            JsonSerializer.Serialize(reloaded.Find(item.Row.GetType(), item.Key))));
    }

    [Fact]
    public void DeletingAProtocolDeletesItsSectionsAndSteps()
    {
        var notebook = library.OpenStandalone();
        using (var context = notebook.CreateContext())
        {
            context.Add(SampleProtocol("Lysis"));
            context.Add(SampleProtocol("Digest"));
            context.SaveChanges();
        }

        using (var context = notebook.CreateContext())
        {
            context.Remove(context.Protocols.Single(protocol => protocol.ProtocolTitle == "Lysis"));
            context.SaveChanges();
        }

        using var reloaded = notebook.CreateContext();
        var remaining = reloaded.Protocols.Include(protocol => protocol.Sections).ThenInclude(section => section.Steps).Single();
        Assert.Equal("Digest step", Assert.Single(Assert.Single(remaining.Sections).Steps).StepDescription);
        Assert.Equal((1, 1), (reloaded.ProtocolSections.Count(), reloaded.ProtocolSteps.Count()));
    }

    [Fact]
    public void DatesAreSortedByInstantAndChangesInsideListsAreSaved()
    {
        var notebook = library.OpenStandalone();
        var noon = new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
        using (var context = notebook.CreateContext())
        {
            context.Add(new CachedProject { ProjectName = "Later", CreatedAt = noon });
            context.Add(new CachedProject { ProjectName = "Earlier", CreatedAt = new DateTimeOffset(2026, 12, 30, 12, 30, 0, TimeSpan.FromHours(1)) });
            context.Add(new CachedMetadataColumn { ServerId = -1, MetadataTableServerId = 1, Name = "organism", Type = "characteristics" });
            context.SaveChanges();
        }

        using (var context = notebook.CreateContext())
        {
            Assert.Equal(["Earlier", "Later"], context.Projects.OrderBy(project => project.CreatedAt).Select(project => project.ProjectName));
            Assert.Equal("Earlier", context.Projects.Single(project => project.CreatedAt < noon).ProjectName);
            var column = context.MetadataColumns.Single();
            column.Modifiers.Add(new MetadataColumnModifier("1-2", "mus musculus"));
            column.Units.Add("kg");
            context.SaveChanges();
        }

        using var reloaded = notebook.CreateContext();
        Assert.Equal([new MetadataColumnModifier("1-2", "mus musculus")], reloaded.MetadataColumns.Single().Modifiers);
        Assert.Equal(["kg"], reloaded.MetadataColumns.Single().Units);
    }

    [Fact]
    public void EachServerEachUserAndTheOfflineNotebookAreSeparate()
    {
        var server = Guid.NewGuid();
        var (first, second, colleague) = (new AccountKey(server, 1), new AccountKey(Guid.NewGuid(), 1), new AccountKey(server, 2));
        AddProject(library.OpenServer(first), "First server");
        AddProject(library.OpenServer(second), "Second server");
        AddProject(library.OpenServer(colleague), "Colleague");
        AddProject(library.OpenStandalone(), "Offline");

        Assert.Equal(["Colleague"], ProjectNames(library.OpenServer(colleague)));
        Assert.Equal(["First server"], ProjectNames(library.OpenServer(first)));
        Assert.Equal(["Second server"], ProjectNames(library.OpenServer(second)));
        Assert.Equal(["Offline"], ProjectNames(library.OpenStandalone()));
    }

    [Fact]
    public void ANotebookFromANewerVersionIsLeftAlone()
    {
        var notebook = library.OpenStandalone();
        AddProject(notebook, "Kept");
        using (var context = notebook.CreateContext())
        {
            context.Database.ExecuteSqlRaw("INSERT INTO __EFMigrationsHistory VALUES ('99990101000000_Future', '99.0.0')");
        }

        var failure = Assert.Throws<NotebookUnavailableException>(library.OpenStandalone);

        Assert.Contains("newer version", failure.Message, StringComparison.Ordinal);
        Assert.Equal(["Kept"], ProjectNames(notebook));
    }

    [Fact]
    public void AFileThatIsNotANotebookIsReportedAndKept()
    {
        var file = paths.StandaloneNotebook.DatabaseFile;
        Directory.CreateDirectory(paths.StandaloneNotebook.Directory);
        var content = new string('x', 5000);
        File.WriteAllText(file, content);

        Assert.Throws<NotebookUnavailableException>(library.OpenStandalone);

        SqliteConnection.ClearAllPools();
        Assert.Equal(content, File.ReadAllText(file));
    }

    [Fact]
    public void AnOlderNotebookIsCopiedBeforeItIsUpdated()
    {
        var file = paths.StandaloneNotebook.DatabaseFile;
        Directory.CreateDirectory(paths.StandaloneNotebook.Directory);
        Execute(file, "CREATE TABLE Marker (Value TEXT); INSERT INTO Marker VALUES ('old')");

        AddProject(library.OpenStandalone(), "New");

        Assert.Equal("old", Execute($"{file}.before-update", "SELECT Value FROM Marker"));
        Assert.Equal(0L, Execute($"{file}.before-update", "SELECT COUNT(*) FROM sqlite_master WHERE name = 'Projects'"));
        Assert.Equal("old", Execute(file, "SELECT Value FROM Marker"));
    }

    [Fact]
    public void ReopeningAnUpToDateNotebookMakesNoCopy()
    {
        library.OpenStandalone();
        library.OpenStandalone();

        Assert.Empty(Directory.GetFiles(paths.StandaloneNotebook.Directory, "*.before-update*"));
    }

    private static object? Execute(string file, string sql)
    {
        using var connection = new SqliteConnection($"Data Source={file}");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    private static void AddProject(Notebook notebook, string name)
    {
        using var context = notebook.CreateContext();
        context.Add(new CachedProject { ProjectName = name });
        context.SaveChanges();
    }

    private static List<string> ProjectNames(Notebook notebook)
    {
        using var context = notebook.CreateContext();
        return [.. context.Projects.Select(project => project.ProjectName)];
    }

    private static CachedProtocol SampleProtocol(string title)
    {
        var protocol = new CachedProtocol { ProtocolTitle = title, Enabled = true };
        var section = new CachedProtocolSection { Order = 0 };
        section.Steps.Add(new CachedProtocolStep { StepDescription = $"{title} step", Order = 0 });
        protocol.Sections.Add(section);
        return protocol;
    }

    private static object Sample(Type type, HashSet<string> navigations)
    {
        var row = Activator.CreateInstance(type)!;
        var number = 1;
        foreach (var property in type.GetProperties().Where(property => property.CanWrite && !navigations.Contains(property.Name)))
        {
            property.SetValue(row, SampleValue(property.PropertyType, number++));
        }

        return row;
    }

    private static object SampleValue(Type type, int number)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type.IsGenericType)
        {
            var list = (IList)Activator.CreateInstance(type)!;
            list.Add(SampleValue(type.GetGenericArguments()[0], number));
            list.Add(SampleValue(type.GetGenericArguments()[0], number + 100));
            return list;
        }

        return type switch
        {
            _ when type.IsEnum => Enum.GetValues(type).GetValue(Enum.GetValues(type).Length - 1)!,
            _ when type == typeof(string) => $"välue \"{number}\"",
            _ when type == typeof(int) => number,
            _ when type == typeof(long) => (long)int.MaxValue + number,
            _ when type == typeof(double) => number + 0.1,
            _ when type == typeof(bool) => true,
            _ when type == typeof(Guid) => Guid.NewGuid(),
            _ when type == typeof(DateTimeOffset) => new DateTimeOffset(2026, 12, 30, 9, 8, 7, TimeSpan.Zero).AddTicks(number),
            _ when type == typeof(MetadataColumnModifier) => new MetadataColumnModifier($"{number}", "α"),
            _ => throw new NotSupportedException(type.Name),
        };
    }

    private static void AddProject(Notebook notebook)
    {
        using var context = notebook.CreateContext();
        context.Add(new CachedProject { ProjectName = "Kinases" });
        context.SaveChanges();
    }
}

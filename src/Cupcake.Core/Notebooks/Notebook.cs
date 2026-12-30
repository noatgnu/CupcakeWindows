using System.Data.Common;
using System.Globalization;
using Cupcake.Core.Storage;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Notebooks;

public sealed class Notebook
{
    private const string BackupSuffix = ".before-update";
    private readonly DbContextOptions<NotebookContext> options;
    private readonly string connectionString;

    private Notebook(NotebookPaths paths)
    {
        Paths = paths;
        connectionString = ConnectionString(paths.DatabaseFile);
        options = new DbContextOptionsBuilder<NotebookContext>().UseSqlite(connectionString).Options;
    }

    public NotebookPaths Paths { get; }

    public static Notebook Open(NotebookPaths paths)
    {
        try
        {
            Directory.CreateDirectory(paths.Directory);
            return Updated(new Notebook(paths));
        }
        catch (Exception exception) when (exception is DbException or IOException or UnauthorizedAccessException)
        {
            throw new NotebookUnavailableException(
                "Cupcake couldn't open this notebook. Nothing in it was changed or deleted.", exception);
        }
    }

    public static bool HasUnsentChanges(string databaseFile)
    {
        try
        {
            using var connection = new SqliteConnection(
                new SqliteConnectionStringBuilder { DataSource = databaseFile, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT EXISTS (SELECT 1 FROM \"OutboxEntries\")";
            return Convert.ToBoolean(command.ExecuteScalar(), CultureInfo.InvariantCulture);
        }
        catch (DbException)
        {
            return true;
        }
    }

    public NotebookContext CreateContext() => new(options);

    public void Close()
    {
        using var connection = new SqliteConnection(connectionString);
        SqliteConnection.ClearPool(connection);
    }

    private static Notebook Updated(Notebook notebook)
    {
        try
        {
            notebook.Update();
            return notebook;
        }
        catch
        {
            notebook.Close();
            throw;
        }
    }

    private static string ConnectionString(string file) =>
        new SqliteConnectionStringBuilder { DataSource = file, ForeignKeys = true }.ToString();

    private void Update()
    {
        var existed = File.Exists(Paths.DatabaseFile);
        using var context = CreateContext();
        var known = context.Database.GetMigrations().ToHashSet();
        if (existed && context.Database.GetAppliedMigrations().Any(migration => !known.Contains(migration)))
        {
            throw new NotebookUnavailableException("This notebook was last used by a newer version of Cupcake. Update Cupcake to open it.");
        }

        if (!context.Database.GetPendingMigrations().Any())
        {
            return;
        }

        if (existed)
        {
            BackUp();
        }

        context.Database.Migrate();
    }

    private void BackUp()
    {
        var backup = Paths.DatabaseFile + BackupSuffix;
        var partial = backup + ".partial";
        File.Delete(partial);
        using (var source = new SqliteConnection(connectionString))
        using (var destination = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = partial, Pooling = false }.ToString()))
        {
            source.Open();
            destination.Open();
            source.BackupDatabase(destination);
        }

        File.Move(partial, backup, overwrite: true);
    }
}

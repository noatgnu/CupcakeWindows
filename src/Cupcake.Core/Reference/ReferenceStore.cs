using System.Data.Common;
using System.Globalization;
using Cupcake.Core.Sync;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Cupcake.Core.Reference;

public sealed class ReferenceStore
{
    private const string OpenFailure = "Cupcake couldn't open the reference data on this computer.";
    private const string ReadFailure = "Cupcake couldn't read the reference data on this computer.";
    private const string ImportFailure = "Cupcake couldn't save the reference data on this computer.";
    private const string DamagedDownload = "The downloaded reference data can't be read.";
    private const string ImportCache = "PRAGMA cache_size = -400000";
    private const string ShrinkLog = "PRAGMA wal_checkpoint(TRUNCATE)";
    private const int ReportedRows = 2000;
    private const int CorruptDatabase = 11;
    private const int NotADatabase = 26;
    private readonly string file;
    private readonly string connectionString;
    private readonly DbContextOptions<ReferenceContext> options;
    private readonly TimeProvider clock;
    private readonly Lock opening = new();
    private bool isOpen;

    public ReferenceStore(string file, TimeProvider clock)
    {
        this.file = file;
        this.clock = clock;
        connectionString = new SqliteConnectionStringBuilder { DataSource = file }.ToString();
        options = new DbContextOptionsBuilder<ReferenceContext>().UseSqlite(connectionString).Options;
    }

    public event Action? Changed;

    public Task<IReadOnlyDictionary<string, DateTimeOffset>> ImportsAsync(CancellationToken cancellationToken = default) =>
        ReadAsync<IReadOnlyDictionary<string, DateTimeOffset>>(
            async context => await context.Imports.ToDictionaryAsync(import => import.Database, import => import.ImportedAt, cancellationToken)
                .ConfigureAwait(false),
            new Dictionary<string, DateTimeOffset>(),
            cancellationToken);

    public async Task<IReadOnlyList<OntologyTerm>> SearchAsync(
        OntologySource source, string text, OntologyMatch match, int limit = OntologySearch.ShownPerDatabase, CancellationToken cancellationToken = default)
    {
        var search = text.Trim();
        if (search.Length < OntologySearch.MinimumLength)
        {
            return [];
        }

        var pattern = OntologySearch.PatternFor(search, match);
        return await ReadAsync<IReadOnlyList<OntologyTerm>>(
            async context =>
            {
                return await TermsIn(context, source)
                    .Where(term => term.SearchText.Contains(pattern))
                    .OrderBy(term => term.Id)
                    .Take(limit)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);
            },
            [],
            cancellationToken).ConfigureAwait(false);
    }

    public Task ImportAsync(string database, string downloaded, IProgress<int>? progress, CancellationToken cancellationToken = default) => Task.Run(
        async () =>
        {
            Open();
            try
            {
                await ReplaceAsync(database, downloaded, progress, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is DbException or DbUpdateException or IOException or UnauthorizedAccessException)
            {
                throw new SyncException(ImportFailure, exception);
            }

            Changed?.Invoke();
        },
        cancellationToken);

    public void Close()
    {
        using var connection = new SqliteConnection(connectionString);
        SqliteConnection.ClearPool(connection);
    }

    internal Task<IReadOnlySet<string>> FindAsync(IReadOnlyCollection<OntologySource> sources, IReadOnlyCollection<string> values, CancellationToken cancellationToken) =>
        ReadAsync<IReadOnlySet<string>>(
            async context =>
            {
                var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var (source, some) in sources.SelectMany(source => values.Chunk(ReportedRows).Select(some => (source, some))))
                {
                    var terms = TermsIn(context, source);
                    found.UnionWith(await terms.Where(term => some.Contains(term.Title)).Select(term => term.Title).ToListAsync(cancellationToken).ConfigureAwait(false));
                    found.UnionWith(await terms.Where(term => some.Contains(term.CommonName)).Select(term => term.CommonName!).ToListAsync(cancellationToken).ConfigureAwait(false));
                    found.UnionWith(await terms.Where(term => some.Contains(term.Accession)).Select(term => term.Accession!).ToListAsync(cancellationToken).ConfigureAwait(false));
                }

                return found;
            },
            new HashSet<string>(),
            cancellationToken);

    internal Task<IReadOnlyDictionary<string, OfflineColumnTemplate>> TemplatesForAsync(IReadOnlyCollection<string> columns, CancellationToken cancellationToken) =>
        ReadAsync<IReadOnlyDictionary<string, OfflineColumnTemplate>>(
            async context => (await context.ColumnTemplates.Where(template => columns.Contains(template.ColumnName))
                .OrderBy(template => template.Id)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
                .DistinctBy(template => template.ColumnName, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(template => template.ColumnName, StringComparer.OrdinalIgnoreCase),
            new Dictionary<string, OfflineColumnTemplate>(),
            cancellationToken);

    internal Task<IReadOnlyList<OfflineColumnTemplate>> SearchTemplatesAsync(string text, CancellationToken cancellationToken) =>
        ReadAsync<IReadOnlyList<OfflineColumnTemplate>>(
            async context =>
            [
                .. (await context.ColumnTemplates.OrderBy(template => template.Id).ToListAsync(cancellationToken).ConfigureAwait(false))
                    .Where(template => template.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                        || template.ColumnName.Contains(text, StringComparison.CurrentCultureIgnoreCase)),
            ],
            [],
            cancellationToken);

    private static IQueryable<OntologyTerm> TermsIn(ReferenceContext context, OntologySource source)
    {
        var terms = context.Terms.Where(term => term.Database == source.Database);
        return source.Kind is { } kind ? terms.Where(term => term.Kind == kind) : terms;
    }

    private Task<T> ReadAsync<T>(Func<ReferenceContext, Task<T>> read, T nothing, CancellationToken cancellationToken) => Task.Run(
        async () =>
        {
            if (!File.Exists(file))
            {
                return nothing;
            }

            Open();
            try
            {
                using var context = CreateContext();
                context.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
                return await read(context).ConfigureAwait(false);
            }
            catch (DbException exception)
            {
                throw new SyncException(ReadFailure, exception);
            }
        },
        cancellationToken);

    private ReferenceContext CreateContext() => new(options);

    private void Open()
    {
        lock (opening)
        {
            if (isOpen)
            {
                return;
            }

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                if (!TryUpdate())
                {
                    StartAgain();
                }

                isOpen = true;
            }
            catch (Exception exception) when (exception is DbException or IOException or UnauthorizedAccessException)
            {
                throw new SyncException(OpenFailure, exception);
            }
        }
    }

    private bool TryUpdate()
    {
        try
        {
            using var context = CreateContext();
            var known = context.Database.GetMigrations().ToHashSet();
            if (File.Exists(file) && context.Database.GetAppliedMigrations().Any(migration => !known.Contains(migration)))
            {
                return false;
            }

            context.Database.Migrate();
            return true;
        }
        catch (SqliteException exception) when (exception.SqliteErrorCode is CorruptDatabase or NotADatabase)
        {
            return false;
        }
    }

    private void StartAgain()
    {
        Close();
        foreach (var part in new[] { file, $"{file}-wal", $"{file}-shm" })
        {
            File.Delete(part);
        }

        using var context = CreateContext();
        context.Database.Migrate();
    }

    private async Task ReplaceAsync(string database, string downloaded, IProgress<int>? progress, CancellationToken cancellationToken)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder(connectionString) { Pooling = false }.ToString());
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        using var context = new ReferenceContext(new DbContextOptionsBuilder<ReferenceContext>().UseSqlite(connection).Options);
        await context.Database.ExecuteSqlRawAsync(ImportCache, cancellationToken).ConfigureAwait(false);
        using var transaction = await context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await (database switch
        {
            ReferenceTables.ColumnTemplates => context.ColumnTemplates.ExecuteDeleteAsync(cancellationToken),
            ReferenceTables.Schemas => context.Schemas.ExecuteDeleteAsync(cancellationToken),
            _ => context.Terms.Where(term => term.Database == database).ExecuteDeleteAsync(cancellationToken),
        }).ConfigureAwait(false);
        using var insert = new RowInsert(connection, (SqliteTransaction)transaction.GetDbTransaction(), RowInsert.TableFor(database));
        var saved = 0;
        var read = 0;
        try
        {
            foreach (var values in SourceTable.Read(downloaded, database))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (values is not null)
                {
                    insert.Add(values);
                    saved++;
                }

                if (++read % ReportedRows == 0)
                {
                    progress?.Report(read);
                }
            }
        }
        catch (SourceTableException exception)
        {
            throw new SyncException(DamagedDownload, exception);
        }

        progress?.Report(read);
        await context.Imports.Where(import => import.Database == database).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        context.Add(new ReferenceImport { Database = database, ImportedAt = clock.GetUtcNow(), RowCount = saved });
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        await context.Database.ExecuteSqlRawAsync(ShrinkLog, CancellationToken.None).ConfigureAwait(false);
    }

    private sealed class RowInsert : IDisposable
    {
        private readonly SqliteCommand command;

        public RowInsert(SqliteConnection connection, SqliteTransaction transaction, (string Table, string[] Columns) target)
        {
            command = connection.CreateCommand();
            command.Transaction = transaction;
            var names = string.Join(", ", target.Columns.Select(column => $"\"{column}\""));
            var places = string.Join(", ", target.Columns.Select((_, index) => string.Create(CultureInfo.InvariantCulture, $"$p{index}")));
            command.CommandText = $"INSERT OR IGNORE INTO \"{target.Table}\" ({names}) VALUES ({places})";
            for (var index = 0; index < target.Columns.Length; index++)
            {
                command.Parameters.Add(new SqliteParameter { ParameterName = string.Create(CultureInfo.InvariantCulture, $"$p{index}") });
            }

            command.Prepare();
        }

        public static (string Table, string[] Columns) TableFor(string database) => database switch
        {
            ReferenceTables.ColumnTemplates => (nameof(ReferenceContext.ColumnTemplates), SourceTable.TemplateColumns),
            ReferenceTables.Schemas => (nameof(ReferenceContext.Schemas), SourceTable.SchemaColumns),
            _ => (nameof(ReferenceContext.Terms), SourceTable.TermColumns),
        };

        public void Add(object?[] values)
        {
            for (var index = 0; index < values.Length; index++)
            {
                command.Parameters[index].Value = values[index] ?? DBNull.Value;
            }

            command.ExecuteNonQuery();
        }

        public void Dispose() => command.Dispose();
    }
}

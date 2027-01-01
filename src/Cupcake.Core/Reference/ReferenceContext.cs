using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Cupcake.Core.Reference;

public sealed class ReferenceContext(DbContextOptions<ReferenceContext> options) : DbContext(options)
{
    private const string IgnoresCase = "NOCASE";

    public DbSet<OntologyTerm> Terms => Set<OntologyTerm>();

    public DbSet<OfflineColumnTemplate> ColumnTemplates => Set<OfflineColumnTemplate>();

    public DbSet<OfflineSchema> Schemas => Set<OfflineSchema>();

    public DbSet<ReferenceImport> Imports => Set<ReferenceImport>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<OntologyTerm>(terms =>
        {
            terms.Property(term => term.Title).UseCollation(IgnoresCase);
            terms.Property(term => term.CommonName).UseCollation(IgnoresCase);
            terms.Property(term => term.Accession).UseCollation(IgnoresCase);
            terms.HasIndex(term => term.Database);
            terms.HasIndex(term => new { term.Title, term.Database });
            terms.HasIndex(term => new { term.CommonName, term.Database }).HasFilter("\"CommonName\" IS NOT NULL");
            terms.HasIndex(term => new { term.Accession, term.Database }).HasFilter("\"Accession\" IS NOT NULL");
        });
        modelBuilder.Entity<OfflineColumnTemplate>(templates =>
        {
            templates.Property(template => template.Id).ValueGeneratedNever();
            templates.Property(template => template.ColumnName).UseCollation(IgnoresCase);
            templates.HasIndex(template => template.ColumnName);
        });
        modelBuilder.Entity<OfflineSchema>().HasKey(schema => schema.Name);
        modelBuilder.Entity<ReferenceImport>(imports =>
        {
            imports.HasKey(import => import.Database);
            imports.Property(import => import.ImportedAt).HasConversion(
                new ValueConverter<DateTimeOffset, long>(time => time.UtcTicks, ticks => new DateTimeOffset(ticks, TimeSpan.Zero)));
        });
    }
}

public sealed class ReferenceContextFactory : IDesignTimeDbContextFactory<ReferenceContext>
{
    public ReferenceContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<ReferenceContext>().UseSqlite("Data Source=:memory:").Options);
}

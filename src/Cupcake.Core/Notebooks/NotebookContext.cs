using System.Text.Json;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Cupcake.Core.Notebooks;

public sealed class NotebookContext(DbContextOptions<NotebookContext> options) : DbContext(options)
{
    private const int MaximumEnumLength = 64;

    public DbSet<CachedAnnotationFolder> AnnotationFolders => Set<CachedAnnotationFolder>();

    public DbSet<CachedFavouriteMetadataOption> FavouriteMetadataOptions => Set<CachedFavouriteMetadataOption>();

    public DbSet<CachedFolderAnnotation> FolderAnnotations => Set<CachedFolderAnnotation>();

    public DbSet<CachedInstrument> Instruments => Set<CachedInstrument>();

    public DbSet<CachedInstrumentJob> InstrumentJobs => Set<CachedInstrumentJob>();

    public DbSet<CachedInstrumentJobAnnotation> InstrumentJobAnnotations => Set<CachedInstrumentJobAnnotation>();

    public DbSet<CachedInstrumentJobNote> InstrumentJobNotes => Set<CachedInstrumentJobNote>();

    public DbSet<CachedInstrumentUsage> InstrumentUsages => Set<CachedInstrumentUsage>();

    public DbSet<CachedLabGroup> LabGroups => Set<CachedLabGroup>();

    public DbSet<CachedMaintenanceLog> MaintenanceLogs => Set<CachedMaintenanceLog>();

    public DbSet<CachedColumnTemplateSchema> ColumnTemplateSchemas => Set<CachedColumnTemplateSchema>();

    public DbSet<CachedMetadataColumn> MetadataColumns => Set<CachedMetadataColumn>();

    public DbSet<CachedMetadataTable> MetadataTables => Set<CachedMetadataTable>();

    public DbSet<CachedMetadataTableTemplate> MetadataTableTemplates => Set<CachedMetadataTableTemplate>();

    public DbSet<CachedProject> Projects => Set<CachedProject>();

    public DbSet<CachedProtocol> Protocols => Set<CachedProtocol>();

    public DbSet<CachedProtocolRating> ProtocolRatings => Set<CachedProtocolRating>();

    public DbSet<CachedProtocolSection> ProtocolSections => Set<CachedProtocolSection>();

    public DbSet<CachedProtocolStep> ProtocolSteps => Set<CachedProtocolStep>();

    public DbSet<CachedReagent> Reagents => Set<CachedReagent>();

    public DbSet<CachedReagentAction> ReagentActions => Set<CachedReagentAction>();

    public DbSet<CachedReagentSubscription> ReagentSubscriptions => Set<CachedReagentSubscription>();

    public DbSet<CachedRecordAuthor> RecordAuthors => Set<CachedRecordAuthor>();

    public DbSet<CachedSamplePool> SamplePools => Set<CachedSamplePool>();

    public DbSet<CachedSession> Sessions => Set<CachedSession>();

    public DbSet<CachedSessionAnnotation> SessionAnnotations => Set<CachedSessionAnnotation>();

    public DbSet<CachedSessionAnnotationMetadataLink> SessionAnnotationMetadataLinks => Set<CachedSessionAnnotationMetadataLink>();

    public DbSet<CachedStepAnnotation> StepAnnotations => Set<CachedStepAnnotation>();

    public DbSet<CachedStepReagent> StepReagents => Set<CachedStepReagent>();

    public DbSet<CachedStepVariation> StepVariations => Set<CachedStepVariation>();

    public DbSet<CachedStorageObject> StorageObjects => Set<CachedStorageObject>();

    public DbSet<CachedStoredReagent> StoredReagents => Set<CachedStoredReagent>();

    public DbSet<CachedStoredReagentAnnotation> StoredReagentAnnotations => Set<CachedStoredReagentAnnotation>();

    public DbSet<CachedTimeKeeper> TimeKeepers => Set<CachedTimeKeeper>();

    public DbSet<CachedTranscriptionJob> TranscriptionJobs => Set<CachedTranscriptionJob>();

    public DbSet<CachedTranscriptionTerm> TranscriptionTerms => Set<CachedTranscriptionTerm>();

    public DbSet<CompletedItem> CompletedItems => Set<CompletedItem>();

    public DbSet<ImportedRecord> ImportedRecords => Set<ImportedRecord>();

    public DbSet<InstanceMetadata> InstanceMetadata => Set<InstanceMetadata>();

    public DbSet<OutboxEntry> OutboxEntries => Set<OutboxEntry>();

    internal int? LastOutboxSequence { get; set; }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<UtcTicksConverter>();
        configurationBuilder.Properties<Enum>().HaveConversion<string>().HaveMaxLength(MaximumEnumLength);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        KeyedByServer<CachedAnnotationFolder>(modelBuilder, row => row.ServerId, nameof(CachedAnnotationFolder.SessionServerId));
        KeyedByServer<CachedColumnTemplateSchema>(modelBuilder, row => row.TemplateServerId);
        KeyedByServer<CachedFolderAnnotation>(modelBuilder, row => row.ServerId, nameof(CachedFolderAnnotation.FolderServerId));
        KeyedByServer<CachedInstrument>(modelBuilder, row => row.ServerId);
        KeyedByServer<CachedInstrumentJobAnnotation>(
            modelBuilder, row => row.ServerId, nameof(CachedInstrumentJobAnnotation.InstrumentJobClientId));
        KeyedByServer<CachedLabGroup>(modelBuilder, row => row.ServerId);
        KeyedByServer<CachedMaintenanceLog>(modelBuilder, row => row.ServerId, nameof(CachedMaintenanceLog.InstrumentServerId));
        KeyedByServer<CachedMetadataColumn>(modelBuilder, row => row.ServerId, nameof(CachedMetadataColumn.MetadataTableServerId))
            .Property(column => column.Modifiers)
            .HasConversion<ModifiersConverter, ModifiersComparer>();
        KeyedByServer<CachedMetadataTable>(modelBuilder, row => row.ServerId, nameof(CachedMetadataTable.InstrumentJobClientId));
        KeyedByServer<CachedMetadataTableTemplate>(modelBuilder, row => row.ServerId);
        KeyedByServer<CachedProtocolRating>(modelBuilder, row => row.ProtocolServerId);
        KeyedByServer<CachedReagentSubscription>(modelBuilder, row => row.StoredReagentServerId);
        KeyedByServer<CachedSamplePool>(modelBuilder, row => row.ServerId, nameof(CachedSamplePool.MetadataTableServerId));
        KeyedByServer<CachedStepVariation>(modelBuilder, row => row.ServerId, nameof(CachedStepVariation.StepServerId));
        KeyedByServer<CachedStorageObject>(modelBuilder, row => row.ServerId, nameof(CachedStorageObject.StoredAtServerId));
        KeyedByServer<CachedStoredReagentAnnotation>(
            modelBuilder, row => row.ServerId, nameof(CachedStoredReagentAnnotation.StoredReagentServerId));

        KeyedByClient<CachedFavouriteMetadataOption>(modelBuilder);
        KeyedByClient<CachedInstrumentJob>(modelBuilder);
        KeyedByClient<CachedInstrumentJobNote>(modelBuilder, nameof(CachedInstrumentJobNote.InstrumentJobClientId));
        KeyedByClient<CachedInstrumentUsage>(modelBuilder, nameof(CachedInstrumentUsage.InstrumentServerId));
        KeyedByClient<CachedProject>(modelBuilder);
        KeyedByClient<CachedProtocol>(modelBuilder)
            .HasMany(protocol => protocol.Sections)
            .WithOne(section => section.Protocol)
            .HasForeignKey(section => section.ProtocolClientId)
            .OnDelete(DeleteBehavior.Cascade);
        KeyedByClient<CachedProtocolSection>(modelBuilder)
            .HasMany(section => section.Steps)
            .WithOne(step => step.Section)
            .HasForeignKey(step => step.SectionClientId)
            .OnDelete(DeleteBehavior.Cascade);
        KeyedByClient<CachedProtocolStep>(modelBuilder);
        KeyedByClient<CachedReagent>(modelBuilder);
        KeyedByClient<CachedReagentAction>(modelBuilder, nameof(CachedReagentAction.StoredReagentClientId));
        KeyedByClient<CachedSession>(modelBuilder);
        KeyedByClient<CachedSessionAnnotation>(modelBuilder, nameof(CachedSessionAnnotation.SessionClientId));
        KeyedByClient<CachedStepAnnotation>(
            modelBuilder, nameof(CachedStepAnnotation.SessionClientId), nameof(CachedStepAnnotation.StepClientId));
        KeyedByClient<CachedStepReagent>(modelBuilder, nameof(CachedStepReagent.StepClientId));
        KeyedByClient<CachedStoredReagent>(
            modelBuilder, nameof(CachedStoredReagent.StorageObjectServerId), nameof(CachedStoredReagent.Barcode));
        KeyedByClient<CachedTimeKeeper>(modelBuilder, nameof(CachedTimeKeeper.SessionClientId));
        KeyedByClient<CachedTranscriptionTerm>(modelBuilder);

        modelBuilder.Entity<CachedRecordAuthor>().HasKey(author => new { author.Kind, author.RecordServerId });
        modelBuilder.Entity<CachedSessionAnnotationMetadataLink>(link =>
        {
            link.HasKey(row => row.SessionAnnotationClientId);
            link.Property(row => row.SessionAnnotationClientId).ValueGeneratedNever();
        });
        modelBuilder.Entity<CachedTranscriptionJob>(job =>
        {
            job.HasKey(row => row.AnnotationClientId);
            job.Property(row => row.AnnotationClientId).ValueGeneratedNever();
        });
        modelBuilder.Entity<CompletedItem>().HasKey(item => new { item.SessionClientId, item.ItemClientId });
        modelBuilder.Entity<ImportedRecord>(record =>
        {
            record.HasKey(row => row.ClientId);
            record.Property(row => row.ClientId).ValueGeneratedNever();
        });
        modelBuilder.Entity<InstanceMetadata>().HasKey(metadata => metadata.SingletonKey);
        modelBuilder.Entity<OutboxEntry>(entry =>
        {
            entry.Property(row => row.Id).ValueGeneratedNever();
            entry.HasIndex(row => new { row.Status, row.Sequence });
            entry.HasIndex(row => row.RelatedClientId);
        });
    }

    private static EntityTypeBuilder<TEntity> KeyedByServer<TEntity>(
        ModelBuilder modelBuilder,
        System.Linq.Expressions.Expression<Func<TEntity, object?>> key,
        params string[] indexes)
        where TEntity : class
    {
        var entity = modelBuilder.Entity<TEntity>();
        entity.HasKey(key);
        entity.Property(entity.Metadata.FindPrimaryKey()!.Properties[0].Name).ValueGeneratedNever();
        AddIndexes(entity, indexes);
        return entity;
    }

    private static EntityTypeBuilder<TEntity> KeyedByClient<TEntity>(ModelBuilder modelBuilder, params string[] indexes)
        where TEntity : class
    {
        var entity = modelBuilder.Entity<TEntity>();
        entity.HasKey("ClientId");
        entity.Property("ClientId").ValueGeneratedNever();
        AddIndexes(entity, ["ServerId", .. indexes]);
        return entity;
    }

    private static void AddIndexes<TEntity>(EntityTypeBuilder<TEntity> entity, IEnumerable<string> properties)
        where TEntity : class
    {
        foreach (var property in properties)
        {
            entity.HasIndex(property);
        }
    }

    private sealed class UtcTicksConverter() : ValueConverter<DateTimeOffset, long>(
        date => date.UtcTicks,
        ticks => new DateTimeOffset(ticks, TimeSpan.Zero));

    private sealed class ModifiersConverter() : ValueConverter<List<MetadataColumnModifier>, string>(
        modifiers => JsonSerializer.Serialize(modifiers, JsonSerializerOptions.Default),
        json => JsonSerializer.Deserialize<List<MetadataColumnModifier>>(json, JsonSerializerOptions.Default) ?? new());

    private sealed class ModifiersComparer() : ValueComparer<List<MetadataColumnModifier>>(
        (left, right) => ReferenceEquals(left, right) || (left != null && right != null && left.SequenceEqual(right)),
        modifiers => modifiers.Aggregate(0, (hash, modifier) => HashCode.Combine(hash, modifier)),
        modifiers => modifiers.ToList());
}

using System;
using Cupcake.Core.Notebooks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

#nullable disable

namespace Cupcake.Core.Notebooks.Migrations
{
    [DbContext(typeof(NotebookContext))]
    [Migration("20270101180841_ColumnSchemas")]
    partial class ColumnSchemas
    {
        protected override void BuildTargetModel(ModelBuilder modelBuilder)
        {
#pragma warning disable 612, 618
            modelBuilder.HasAnnotation("ProductVersion", "10.0.16");

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedAnnotationFolder", b =>
                {
                    b.Property<long>("ServerId")
                        .HasColumnType("INTEGER");

                    b.Property<int>("AnnotationsCount")
                        .HasColumnType("INTEGER");

                    b.Property<bool>("CanDelete")
                        .HasColumnType("INTEGER");

                    b.Property<bool>("CanEdit")
                        .HasColumnType("INTEGER");

                    b.Property<int>("ChildFoldersCount")
                        .HasColumnType("INTEGER");

                    b.Property<string>("FolderName")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<long?>("ParentFolderServerId")
                        .HasColumnType("INTEGER");

                    b.Property<long?>("SessionServerId")
                        .HasColumnType("INTEGER");

                    b.HasKey("ServerId");

                    b.HasIndex("SessionServerId");

                    b.ToTable("AnnotationFolders");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedColumnTemplateSchema", b =>
                {
                    b.Property<long>("TemplateServerId")
                        .HasColumnType("INTEGER");

                    b.Property<string>("SchemaName")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.HasKey("TemplateServerId");

                    b.ToTable("ColumnTemplateSchemas");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedFavouriteMetadataOption", b =>
                {
                    b.Property<Guid>("ClientId")
                        .HasColumnType("TEXT");

                    b.Property<string>("DisplayValue")
                        .HasColumnType("TEXT");

                    b.Property<bool>("IsGlobal")
                        .HasColumnType("INTEGER");

                    b.Property<long?>("LabGroupId")
                        .HasColumnType("INTEGER");

                    b.Property<string>("LabGroupName")
                        .HasColumnType("TEXT");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<bool>("PendingDeletion")
                        .HasColumnType("INTEGER");

                    b.Property<long?>("ServerId")
                        .HasColumnType("INTEGER");

                    b.Property<string>("Type")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<long?>("UserId")
                        .HasColumnType("INTEGER");

                    b.Property<string>("UserUsername")
                        .HasColumnType("TEXT");

                    b.Property<string>("Value")
                        .HasColumnType("TEXT");

                    b.HasKey("ClientId");

                    b.HasIndex("ServerId");

                    b.ToTable("FavouriteMetadataOptions");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedFolderAnnotation", b =>
                {
                    b.Property<long>("ServerId")
                        .HasColumnType("INTEGER");

                    b.Property<string>("AnnotationText")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<string>("AnnotationType")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<long>("FolderServerId")
                        .HasColumnType("INTEGER");

                    b.Property<string>("Language")
                        .HasColumnType("TEXT");

                    b.Property<bool>("Transcribed")
                        .HasColumnType("INTEGER");

                    b.Property<string>("Transcription")
                        .HasColumnType("TEXT");

                    b.Property<string>("Translation")
                        .HasColumnType("TEXT");

                    b.HasKey("ServerId");

                    b.HasIndex("FolderServerId");

                    b.ToTable("FolderAnnotations");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedInstrument", b =>
                {
                    b.Property<long>("ServerId")
                        .HasColumnType("INTEGER");

                    b.Property<bool>("AcceptsBookings")
                        .HasColumnType("INTEGER");

                    b.Property<bool>("AllowOverlappingBookings")
                        .HasColumnType("INTEGER");

                    b.Property<long>("CreatedAt")
                        .HasColumnType("INTEGER");

                    b.Property<bool>("Enabled")
                        .HasColumnType("INTEGER");

                    b.Property<string>("InstrumentDescription")
                        .HasColumnType("TEXT");

                    b.Property<string>("InstrumentName")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<bool>("IsVaulted")
                        .HasColumnType("INTEGER");

                    b.Property<bool>("MaintenanceOverdue")
                        .HasColumnType("INTEGER");

                    b.Property<long?>("MetadataTableServerId")
                        .HasColumnType("INTEGER");

                    b.Property<long?>("MissingSince")
                        .HasColumnType("INTEGER");

                    b.Property<long?>("OwnerServerId")
                        .HasColumnType("INTEGER");

                    b.Property<long>("UpdatedAt")
                        .HasColumnType("INTEGER");

                    b.HasKey("ServerId");

                    b.ToTable("Instruments");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedInstrumentJob", b =>
                {
                    b.Property<Guid>("ClientId")
                        .HasColumnType("TEXT");

                    b.Property<bool>("CanEditStaffOnlyColumns")
                        .HasColumnType("INTEGER");

                    b.Property<string>("CompletedAt")
                        .HasColumnType("TEXT");

                    b.Property<string>("CostCenter")
                        .HasColumnType("TEXT");

                    b.Property<long>("CreatedAt")
                        .HasColumnType("INTEGER");

                    b.Property<string>("Funder")
                        .HasColumnType("TEXT");

                    b.Property<long?>("InstrumentServerId")
                        .HasColumnType("INTEGER");

                    b.Property<string>("JobName")
                        .HasColumnType("TEXT");

                    b.Property<string>("JobType")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<long?>("LabGroupServerId")
                        .HasColumnType("INTEGER");

                    b.Property<long?>("MetadataTableServerId")
                        .HasColumnType("INTEGER");

                    b.Property<long?>("OwnerServerId")
                        .HasColumnType("INTEGER");

                    b.Property<string>("OwnerUsername")
                        .HasColumnType("TEXT");

                    b.Property<Guid?>("ProjectClientId")
                        .HasColumnType("TEXT");

                    b.Property<long?>("ServerId")
                        .HasColumnType("INTEGER");

                    b.PrimitiveCollection<string>("StaffServerIds")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.PrimitiveCollection<string>("StaffUsernames")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<string>("SubmittedAt")
                        .HasColumnType("TEXT");

                    b.Property<long>("UpdatedAt")
                        .HasColumnType("INTEGER");

                    b.HasKey("ClientId");

                    b.HasIndex("ServerId");

                    b.ToTable("InstrumentJobs");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedInstrumentJobAnnotation", b =>
                {
                    b.Property<long>("ServerId")
                        .HasColumnType("INTEGER");

                    b.Property<string>("AnnotationText")
                        .HasColumnType("TEXT");

                    b.Property<string>("AnnotationType")
                        .HasColumnType("TEXT");

                    b.Property<Guid>("InstrumentJobClientId")
                        .HasColumnType("TEXT");

                    b.Property<long?>("InstrumentUsageServerId")
                        .HasColumnType("INTEGER");

                    b.Property<int>("Order")
                        .HasColumnType("INTEGER");

                    b.Property<string>("Role")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.HasKey("ServerId");

                    b.HasIndex("InstrumentJobClientId");

                    b.ToTable("InstrumentJobAnnotations");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedInstrumentJobNote", b =>
                {
                    b.Property<Guid>("ClientId")
                        .HasColumnType("TEXT");

                    b.Property<long?>("AnnotationServerId")
                        .HasColumnType("INTEGER");

                    b.Property<string>("AnnotationText")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<string>("AnnotationType")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<string>("AuthorUsername")
                        .HasColumnType("TEXT");

                    b.Property<bool>("CanDelete")
                        .HasColumnType("INTEGER");

                    b.Property<bool>("CanEdit")
                        .HasColumnType("INTEGER");

                    b.Property<string>("CreatedAt")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<bool>("HasFile")
                        .HasColumnType("INTEGER");

                    b.Property<Guid>("InstrumentJobClientId")
                        .HasColumnType("TEXT");

                    b.Property<string>("Language")
                        .HasColumnType("TEXT");

                    b.Property<int>("Order")
                        .HasColumnType("INTEGER");

                    b.Property<string>("PendingFileName")
                        .HasColumnType("TEXT");

                    b.Property<string>("Role")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<bool>("Scratched")
                        .HasColumnType("INTEGER");

                    b.Property<long?>("ServerId")
                        .HasColumnType("INTEGER");

                    b.Property<bool>("Transcribed")
                        .HasColumnType("INTEGER");

                    b.Property<string>("Transcription")
                        .HasColumnType("TEXT");

                    b.Property<string>("Translation")
                        .HasColumnType("TEXT");

                    b.HasKey("ClientId");

                    b.HasIndex("InstrumentJobClientId");

                    b.HasIndex("ServerId");

                    b.ToTable("InstrumentJobNotes");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedInstrumentUsage", b =>
                {
                    b.Property<Guid>("ClientId")
                        .HasColumnType("TEXT");

                    b.Property<bool>("Approved")
                        .HasColumnType("INTEGER");

                    b.Property<string>("InstrumentName")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<long>("InstrumentServerId")
                        .HasColumnType("INTEGER");

                    b.Property<bool>("Maintenance")
                        .HasColumnType("INTEGER");

                    b.Property<long?>("ServerId")
                        .HasColumnType("INTEGER");

                    b.Property<string>("TimeEnded")
                        .HasColumnType("TEXT");

                    b.Property<string>("TimeStarted")
                        .HasColumnType("TEXT");

                    b.Property<string>("UsageDescription")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.HasKey("ClientId");

                    b.HasIndex("InstrumentServerId");

                    b.HasIndex("ServerId");

                    b.ToTable("InstrumentUsages");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedLabGroup", b =>
                {
                    b.Property<long>("ServerId")
                        .HasColumnType("INTEGER");

                    b.Property<bool>("AllowMemberInvites")
                        .HasColumnType("INTEGER");

                    b.Property<bool>("AllowProcessJobs")
                        .HasColumnType("INTEGER");

                    b.Property<bool>("CanInvite")
                        .HasColumnType("INTEGER");

                    b.Property<bool>("CanManage")
                        .HasColumnType("INTEGER");

                    b.Property<bool>("CanProcessJobs")
                        .HasColumnType("INTEGER");

                    b.Property<long>("CreatedAt")
                        .HasColumnType("INTEGER");

                    b.Property<string>("CreatorName")
                        .HasColumnType("TEXT");

                    b.Property<long?>("CreatorServerId")
                        .HasColumnType("INTEGER");

                    b.PrimitiveCollection<string>("FullPathNames")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<string>("GroupDescription")
                        .HasColumnType("TEXT");

                    b.Property<bool>("IsActive")
                        .HasColumnType("INTEGER");

                    b.Property<bool>("IsCreator")
                        .HasColumnType("INTEGER");

                    b.Property<bool>("IsMember")
                        .HasColumnType("INTEGER");

                    b.Property<int>("MemberCount")
                        .HasColumnType("INTEGER");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<long?>("ParentGroupServerId")
                        .HasColumnType("INTEGER");

                    b.Property<int>("SubGroupsCount")
                        .HasColumnType("INTEGER");

                    b.Property<long>("UpdatedAt")
                        .HasColumnType("INTEGER");

                    b.HasKey("ServerId");

                    b.ToTable("LabGroups");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedMaintenanceLog", b =>
                {
                    b.Property<long>("ServerId")
                        .HasColumnType("INTEGER");

                    b.Property<string>("InstrumentName")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<long>("InstrumentServerId")
                        .HasColumnType("INTEGER");

                    b.Property<bool>("IsTemplate")
                        .HasColumnType("INTEGER");

                    b.Property<string>("MaintenanceDate")
                        .HasColumnType("TEXT");

                    b.Property<string>("MaintenanceDescription")
                        .HasColumnType("TEXT");

                    b.Property<string>("MaintenanceNotes")
                        .HasColumnType("TEXT");

                    b.Property<string>("MaintenanceType")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.HasKey("ServerId");

                    b.HasIndex("InstrumentServerId");

                    b.ToTable("MaintenanceLogs");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedMetadataColumn", b =>
                {
                    b.Property<long>("ServerId")
                        .HasColumnType("INTEGER");

                    b.Property<int>("ColumnPosition")
                        .HasColumnType("INTEGER");

                    b.Property<string>("CustomValidationRulesJson")
                        .HasColumnType("TEXT");

                    b.Property<string>("DisplayName")
                        .HasColumnType("TEXT");

                    b.Property<bool>("Hidden")
                        .HasColumnType("INTEGER");

                    b.Property<string>("InputType")
                        .HasColumnType("TEXT");

                    b.Property<bool>("Mandatory")
                        .HasColumnType("INTEGER");

                    b.Property<long>("MetadataTableServerId")
                        .HasColumnType("INTEGER");

                    b.Property<string>("Modifiers")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<bool>("NotApplicable")
                        .HasColumnType("INTEGER");

                    b.Property<bool>("NotAvailable")
                        .HasColumnType("INTEGER");

                    b.PrimitiveCollection<string>("OntologyOptions")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<string>("OntologyType")
                        .HasColumnType("TEXT");

                    b.PrimitiveCollection<string>("PossibleDefaultValues")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<bool>("Readonly")
                        .HasColumnType("INTEGER");

                    b.Property<bool>("StaffOnly")
                        .HasColumnType("INTEGER");

                    b.Property<long?>("TemplateServerId")
                        .HasColumnType("INTEGER");

                    b.Property<string>("Type")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.PrimitiveCollection<string>("Units")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<string>("UpdatedAt")
                        .HasColumnType("TEXT");

                    b.Property<string>("ValidatorsJson")
                        .HasColumnType("TEXT");

                    b.Property<string>("Value")
                        .HasColumnType("TEXT");

                    b.HasKey("ServerId");

                    b.HasIndex("MetadataTableServerId");

                    b.ToTable("MetadataColumns");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedMetadataTable", b =>
                {
                    b.Property<long>("ServerId")
                        .HasColumnType("INTEGER");

                    b.Property<bool>("CanEdit")
                        .HasColumnType("INTEGER");

                    b.Property<Guid?>("InstrumentJobClientId")
                        .HasColumnType("TEXT");

                    b.Property<bool>("IsLocked")
                        .HasColumnType("INTEGER");

                    b.Property<bool>("IsPublished")
                        .HasColumnType("INTEGER");

                    b.Property<string>("LabGroupName")
                        .HasColumnType("TEXT");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<string>("OwnerUsername")
                        .HasColumnType("TEXT");

                    b.Property<int>("SampleCount")
                        .HasColumnType("INTEGER");

                    b.Property<string>("TableDescription")
                        .HasColumnType("TEXT");

                    b.Property<string>("Version")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.HasKey("ServerId");

                    b.HasIndex("InstrumentJobClientId");

                    b.ToTable("MetadataTables");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedMetadataTableTemplate", b =>
                {
                    b.Property<long>("ServerId")
                        .HasColumnType("INTEGER");

                    b.Property<bool>("CanDelete")
                        .HasColumnType("INTEGER");

                    b.Property<bool>("CanEdit")
                        .HasColumnType("INTEGER");

                    b.Property<int>("ColumnCount")
                        .HasColumnType("INTEGER");

                    b.Property<long>("CreatedAt")
                        .HasColumnType("INTEGER");

                    b.Property<bool>("IsDefault")
                        .HasColumnType("INTEGER");

                    b.Property<long?>("LabGroupServerId")
                        .HasColumnType("INTEGER");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<string>("OwnerUsername")
                        .HasColumnType("TEXT");

                    b.PrimitiveCollection<string>("SchemaNames")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<string>("TemplateDescription")
                        .HasColumnType("TEXT");

                    b.Property<long>("UpdatedAt")
                        .HasColumnType("INTEGER");

                    b.Property<string>("Visibility")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.HasKey("ServerId");

                    b.ToTable("MetadataTableTemplates");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedProject", b =>
                {
                    b.Property<Guid>("ClientId")
                        .HasColumnType("TEXT");

                    b.Property<long>("CreatedAt")
                        .HasColumnType("INTEGER");

                    b.Property<long?>("MissingSince")
                        .HasColumnType("INTEGER");

                    b.Property<string>("ProjectDescription")
                        .HasColumnType("TEXT");

                    b.Property<string>("ProjectName")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<long?>("ServerId")
                        .HasColumnType("INTEGER");

                    b.Property<long>("UpdatedAt")
                        .HasColumnType("INTEGER");

                    b.HasKey("ClientId");

                    b.HasIndex("ServerId");

                    b.ToTable("Projects");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedProtocol", b =>
                {
                    b.Property<Guid>("ClientId")
                        .HasColumnType("TEXT");

                    b.Property<long>("CreatedAt")
                        .HasColumnType("INTEGER");

                    b.PrimitiveCollection<string>("EditorServerIds")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<bool>("Enabled")
                        .HasColumnType("INTEGER");

                    b.Property<bool>("IsLocallyAuthored")
                        .HasColumnType("INTEGER");

                    b.Property<long?>("MissingSince")
                        .HasColumnType("INTEGER");

                    b.Property<long?>("OwnerServerId")
                        .HasColumnType("INTEGER");

                    b.Property<string>("ProtocolDescription")
                        .HasColumnType("TEXT");

                    b.Property<string>("ProtocolTitle")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<long?>("ServerId")
                        .HasColumnType("INTEGER");

                    b.Property<long>("UpdatedAt")
                        .HasColumnType("INTEGER");

                    b.PrimitiveCollection<string>("ViewerServerIds")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.HasKey("ClientId");

                    b.HasIndex("ServerId");

                    b.ToTable("Protocols");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedProtocolRating", b =>
                {
                    b.Property<long>("ProtocolServerId")
                        .HasColumnType("INTEGER");

                    b.Property<int>("ComplexityRating")
                        .HasColumnType("INTEGER");

                    b.Property<int>("DurationRating")
                        .HasColumnType("INTEGER");

                    b.Property<long>("ServerId")
                        .HasColumnType("INTEGER");

                    b.HasKey("ProtocolServerId");

                    b.ToTable("ProtocolRatings");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedProtocolSection", b =>
                {
                    b.Property<Guid>("ClientId")
                        .HasColumnType("TEXT");

                    b.Property<int>("Order")
                        .HasColumnType("INTEGER");

                    b.Property<Guid?>("ProtocolClientId")
                        .HasColumnType("TEXT");

                    b.Property<string>("SectionDescription")
                        .HasColumnType("TEXT");

                    b.Property<int?>("SectionDuration")
                        .HasColumnType("INTEGER");

                    b.Property<long?>("ServerId")
                        .HasColumnType("INTEGER");

                    b.HasKey("ClientId");

                    b.HasIndex("ProtocolClientId");

                    b.HasIndex("ServerId");

                    b.ToTable("ProtocolSections");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedProtocolStep", b =>
                {
                    b.Property<Guid>("ClientId")
                        .HasColumnType("TEXT");

                    b.Property<int>("Order")
                        .HasColumnType("INTEGER");

                    b.Property<Guid?>("SectionClientId")
                        .HasColumnType("TEXT");

                    b.Property<long?>("ServerId")
                        .HasColumnType("INTEGER");

                    b.Property<string>("StepDescription")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<int?>("StepDuration")
                        .HasColumnType("INTEGER");

                    b.HasKey("ClientId");

                    b.HasIndex("SectionClientId");

                    b.HasIndex("ServerId");

                    b.ToTable("ProtocolSteps");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedReagent", b =>
                {
                    b.Property<Guid>("ClientId")
                        .HasColumnType("TEXT");

                    b.Property<long>("CreatedAt")
                        .HasColumnType("INTEGER");

                    b.Property<long?>("MissingSince")
                        .HasColumnType("INTEGER");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<long?>("ServerId")
                        .HasColumnType("INTEGER");

                    b.Property<string>("Unit")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<long>("UpdatedAt")
                        .HasColumnType("INTEGER");

                    b.HasKey("ClientId");

                    b.HasIndex("ServerId");

                    b.ToTable("Reagents");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedReagentAction", b =>
                {
                    b.Property<Guid>("ClientId")
                        .HasColumnType("TEXT");

                    b.Property<string>("ActionType")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<long>("CreatedAt")
                        .HasColumnType("INTEGER");

                    b.Property<string>("Notes")
                        .HasColumnType("TEXT");

                    b.Property<double>("Quantity")
                        .HasColumnType("REAL");

                    b.Property<long?>("ServerId")
                        .HasColumnType("INTEGER");

                    b.Property<long?>("SessionServerId")
                        .HasColumnType("INTEGER");

                    b.Property<long?>("StepReagentServerId")
                        .HasColumnType("INTEGER");

                    b.Property<long?>("StepServerId")
                        .HasColumnType("INTEGER");

                    b.Property<Guid>("StoredReagentClientId")
                        .HasColumnType("TEXT");

                    b.HasKey("ClientId");

                    b.HasIndex("ServerId");

                    b.HasIndex("StoredReagentClientId");

                    b.ToTable("ReagentActions");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedReagentSubscription", b =>
                {
                    b.Property<long>("StoredReagentServerId")
                        .HasColumnType("INTEGER");

                    b.Property<bool>("NotifyOnExpiry")
                        .HasColumnType("INTEGER");

                    b.Property<bool>("NotifyOnLowStock")
                        .HasColumnType("INTEGER");

                    b.Property<long>("ServerId")
                        .HasColumnType("INTEGER");

                    b.HasKey("StoredReagentServerId");

                    b.ToTable("ReagentSubscriptions");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedRecordAuthor", b =>
                {
                    b.Property<string>("Kind")
                        .HasMaxLength(64)
                        .HasColumnType("TEXT");

                    b.Property<long>("RecordServerId")
                        .HasColumnType("INTEGER");

                    b.Property<long?>("AuthorServerId")
                        .HasColumnType("INTEGER");

                    b.Property<string>("AuthorUsername")
                        .HasColumnType("TEXT");

                    b.HasKey("Kind", "RecordServerId");

                    b.ToTable("RecordAuthors");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedSamplePool", b =>
                {
                    b.Property<long>("ServerId")
                        .HasColumnType("INTEGER");

                    b.Property<bool>("IsReference")
                        .HasColumnType("INTEGER");

                    b.Property<long>("MetadataTableServerId")
                        .HasColumnType("INTEGER");

                    b.Property<string>("PoolDescription")
                        .HasColumnType("TEXT");

                    b.Property<string>("PoolName")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.PrimitiveCollection<string>("PooledAndIndependentSamples")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.PrimitiveCollection<string>("PooledOnlySamples")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<string>("SdrfValue")
                        .HasColumnType("TEXT");

                    b.Property<int>("TotalSamples")
                        .HasColumnType("INTEGER");

                    b.HasKey("ServerId");

                    b.HasIndex("MetadataTableServerId");

                    b.ToTable("SamplePools");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedSession", b =>
                {
                    b.Property<Guid>("ClientId")
                        .HasColumnType("TEXT");

                    b.Property<long>("CreatedAt")
                        .HasColumnType("INTEGER");

                    b.PrimitiveCollection<string>("EditorServerIds")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<bool>("Enabled")
                        .HasColumnType("INTEGER");

                    b.Property<bool?>("IsRunning")
                        .HasColumnType("INTEGER");

                    b.Property<Guid?>("LastViewedStepClientId")
                        .HasColumnType("TEXT");

                    b.Property<string>("Name")
                        .HasColumnType("TEXT");

                    b.Property<long?>("OwnerServerId")
                        .HasColumnType("INTEGER");

                    b.PrimitiveCollection<string>("ProjectServerIds")
                        .HasColumnType("TEXT");

                    b.PrimitiveCollection<string>("ProtocolClientIds")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.PrimitiveCollection<string>("ProtocolServerIds")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<long?>("ServerId")
                        .HasColumnType("INTEGER");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<string>("UniqueId")
                        .HasColumnType("TEXT");

                    b.PrimitiveCollection<string>("ViewerServerIds")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.HasKey("ClientId");

                    b.HasIndex("ServerId");

                    b.ToTable("Sessions");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedSessionAnnotation", b =>
                {
                    b.Property<Guid>("ClientId")
                        .HasColumnType("TEXT");

                    b.Property<string>("AnnotationText")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<string>("AnnotationType")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<string>("CreatedAt")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<string>("Language")
                        .HasColumnType("TEXT");

                    b.Property<int>("Order")
                        .HasColumnType("INTEGER");

                    b.Property<string>("PendingFileName")
                        .HasColumnType("TEXT");

                    b.Property<bool>("Scratched")
                        .HasColumnType("INTEGER");

                    b.Property<long?>("ServerId")
                        .HasColumnType("INTEGER");

                    b.Property<Guid>("SessionClientId")
                        .HasColumnType("TEXT");

                    b.Property<string>("Transcription")
                        .HasColumnType("TEXT");

                    b.Property<string>("Translation")
                        .HasColumnType("TEXT");

                    b.HasKey("ClientId");

                    b.HasIndex("ServerId");

                    b.HasIndex("SessionClientId");

                    b.ToTable("SessionAnnotations");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedSessionAnnotationMetadataLink", b =>
                {
                    b.Property<Guid>("SessionAnnotationClientId")
                        .HasColumnType("TEXT");

                    b.Property<long>("MetadataTableServerId")
                        .HasColumnType("INTEGER");

                    b.HasKey("SessionAnnotationClientId");

                    b.ToTable("SessionAnnotationMetadataLinks");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedStepAnnotation", b =>
                {
                    b.Property<Guid>("ClientId")
                        .HasColumnType("TEXT");

                    b.Property<string>("AnnotationText")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<string>("AnnotationType")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<string>("CreatedAt")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<long?>("InstrumentUsageServerId")
                        .HasColumnType("INTEGER");

                    b.Property<string>("Language")
                        .HasColumnType("TEXT");

                    b.Property<int>("Order")
                        .HasColumnType("INTEGER");

                    b.Property<string>("PendingFileName")
                        .HasColumnType("TEXT");

                    b.Property<bool>("Scratched")
                        .HasColumnType("INTEGER");

                    b.Property<long?>("ServerId")
                        .HasColumnType("INTEGER");

                    b.Property<Guid>("SessionClientId")
                        .HasColumnType("TEXT");

                    b.Property<Guid>("StepClientId")
                        .HasColumnType("TEXT");

                    b.Property<string>("Transcription")
                        .HasColumnType("TEXT");

                    b.Property<string>("Translation")
                        .HasColumnType("TEXT");

                    b.HasKey("ClientId");

                    b.HasIndex("ServerId");

                    b.HasIndex("SessionClientId");

                    b.HasIndex("StepClientId");

                    b.ToTable("StepAnnotations");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedStepReagent", b =>
                {
                    b.Property<Guid>("ClientId")
                        .HasColumnType("TEXT");

                    b.Property<double>("Quantity")
                        .HasColumnType("REAL");

                    b.Property<Guid>("ReagentClientId")
                        .HasColumnType("TEXT");

                    b.Property<bool>("Scalable")
                        .HasColumnType("INTEGER");

                    b.Property<double>("ScalableFactor")
                        .HasColumnType("REAL");

                    b.Property<long?>("ServerId")
                        .HasColumnType("INTEGER");

                    b.Property<Guid>("StepClientId")
                        .HasColumnType("TEXT");

                    b.HasKey("ClientId");

                    b.HasIndex("ServerId");

                    b.HasIndex("StepClientId");

                    b.ToTable("StepReagents");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedStepVariation", b =>
                {
                    b.Property<long>("ServerId")
                        .HasColumnType("INTEGER");

                    b.Property<long?>("SessionServerId")
                        .HasColumnType("INTEGER");

                    b.Property<long>("StepServerId")
                        .HasColumnType("INTEGER");

                    b.Property<string>("VariationDescription")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<int>("VariationDuration")
                        .HasColumnType("INTEGER");

                    b.HasKey("ServerId");

                    b.HasIndex("StepServerId");

                    b.ToTable("StepVariations");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedStorageObject", b =>
                {
                    b.Property<long>("ServerId")
                        .HasColumnType("INTEGER");

                    b.PrimitiveCollection<string>("AccessLabGroups")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<long>("CreatedAt")
                        .HasColumnType("INTEGER");

                    b.Property<string>("ObjectDescription")
                        .HasColumnType("TEXT");

                    b.Property<string>("ObjectName")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<string>("ObjectType")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<string>("PngBase64")
                        .HasColumnType("TEXT");

                    b.Property<long?>("StoredAtServerId")
                        .HasColumnType("INTEGER");

                    b.Property<long>("UpdatedAt")
                        .HasColumnType("INTEGER");

                    b.HasKey("ServerId");

                    b.HasIndex("StoredAtServerId");

                    b.ToTable("StorageObjects");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedStoredReagent", b =>
                {
                    b.Property<Guid>("ClientId")
                        .HasColumnType("TEXT");

                    b.Property<bool>("AccessAll")
                        .HasColumnType("INTEGER");

                    b.PrimitiveCollection<string>("AccessLabGroups")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.PrimitiveCollection<string>("AccessUsers")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<string>("Barcode")
                        .HasColumnType("TEXT");

                    b.Property<long>("CreatedAt")
                        .HasColumnType("INTEGER");

                    b.Property<double>("CurrentQuantity")
                        .HasColumnType("REAL");

                    b.Property<string>("ExpirationDate")
                        .HasColumnType("TEXT");

                    b.Property<double?>("LowStockThreshold")
                        .HasColumnType("REAL");

                    b.Property<long?>("MetadataTableServerId")
                        .HasColumnType("INTEGER");

                    b.Property<long?>("MissingSince")
                        .HasColumnType("INTEGER");

                    b.Property<double?>("MolecularWeight")
                        .HasColumnType("REAL");

                    b.Property<string>("Notes")
                        .HasColumnType("TEXT");

                    b.Property<bool>("NotifyOnLowStock")
                        .HasColumnType("INTEGER");

                    b.Property<string>("PngBase64")
                        .HasColumnType("TEXT");

                    b.Property<double>("Quantity")
                        .HasColumnType("REAL");

                    b.Property<Guid?>("ReagentClientId")
                        .HasColumnType("TEXT");

                    b.Property<string>("ReagentName")
                        .HasColumnType("TEXT");

                    b.Property<long?>("ReagentServerId")
                        .HasColumnType("INTEGER");

                    b.Property<string>("ReagentUnit")
                        .HasColumnType("TEXT");

                    b.Property<long?>("ServerId")
                        .HasColumnType("INTEGER");

                    b.Property<bool>("Shareable")
                        .HasColumnType("INTEGER");

                    b.Property<string>("StorageObjectName")
                        .HasColumnType("TEXT");

                    b.Property<long?>("StorageObjectServerId")
                        .HasColumnType("INTEGER");

                    b.Property<long>("UpdatedAt")
                        .HasColumnType("INTEGER");

                    b.HasKey("ClientId");

                    b.HasIndex("Barcode");

                    b.HasIndex("ServerId");

                    b.HasIndex("StorageObjectServerId");

                    b.ToTable("StoredReagents");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedStoredReagentAnnotation", b =>
                {
                    b.Property<long>("ServerId")
                        .HasColumnType("INTEGER");

                    b.Property<string>("AnnotationText")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<string>("AnnotationType")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<string>("FolderName")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<long>("FolderServerId")
                        .HasColumnType("INTEGER");

                    b.Property<bool>("Scratched")
                        .HasColumnType("INTEGER");

                    b.Property<long>("StoredReagentServerId")
                        .HasColumnType("INTEGER");

                    b.HasKey("ServerId");

                    b.HasIndex("StoredReagentServerId");

                    b.ToTable("StoredReagentAnnotations");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedTimeKeeper", b =>
                {
                    b.Property<Guid>("ClientId")
                        .HasColumnType("TEXT");

                    b.Property<int>("CurrentDuration")
                        .HasColumnType("INTEGER");

                    b.Property<int>("OriginalDuration")
                        .HasColumnType("INTEGER");

                    b.Property<long?>("ServerId")
                        .HasColumnType("INTEGER");

                    b.Property<Guid>("SessionClientId")
                        .HasColumnType("TEXT");

                    b.Property<string>("StartTime")
                        .HasColumnType("TEXT");

                    b.Property<bool>("Started")
                        .HasColumnType("INTEGER");

                    b.Property<Guid?>("StepClientId")
                        .HasColumnType("TEXT");

                    b.HasKey("ClientId");

                    b.HasIndex("ServerId");

                    b.HasIndex("SessionClientId");

                    b.ToTable("TimeKeepers");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedTranscriptionJob", b =>
                {
                    b.Property<Guid>("AnnotationClientId")
                        .HasColumnType("TEXT");

                    b.Property<int>("Attempts")
                        .HasColumnType("INTEGER");

                    b.Property<string>("AudioFileName")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<double>("ClipDurationSeconds")
                        .HasColumnType("REAL");

                    b.Property<long>("CreatedAt")
                        .HasColumnType("INTEGER");

                    b.Property<string>("EngineKind")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<string>("LanguageCode")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<string>("LastError")
                        .HasColumnType("TEXT");

                    b.Property<string>("SpokenFormsJson")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<string>("State")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("TEXT");

                    b.Property<bool>("TranslateToEnglish")
                        .HasColumnType("INTEGER");

                    b.Property<string>("VocabularyJson")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.HasKey("AnnotationClientId");

                    b.ToTable("TranscriptionJobs");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedTranscriptionTerm", b =>
                {
                    b.Property<Guid>("ClientId")
                        .HasColumnType("TEXT");

                    b.Property<bool>("CanEdit")
                        .HasColumnType("INTEGER");

                    b.Property<long>("CreatedAt")
                        .HasColumnType("INTEGER");

                    b.Property<bool>("PendingDeletion")
                        .HasColumnType("INTEGER");

                    b.Property<bool>("PendingUpdate")
                        .HasColumnType("INTEGER");

                    b.Property<Guid?>("ProjectClientId")
                        .HasColumnType("TEXT");

                    b.Property<long?>("ProjectServerId")
                        .HasColumnType("INTEGER");

                    b.Property<Guid?>("ProtocolClientId")
                        .HasColumnType("TEXT");

                    b.Property<long?>("ProtocolServerId")
                        .HasColumnType("INTEGER");

                    b.Property<string>("Scope")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("TEXT");

                    b.Property<long?>("ServerId")
                        .HasColumnType("INTEGER");

                    b.Property<string>("SpokenForm")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<string>("Text")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.HasKey("ClientId");

                    b.HasIndex("ServerId");

                    b.ToTable("TranscriptionTerms");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CompletedItem", b =>
                {
                    b.Property<Guid>("SessionClientId")
                        .HasColumnType("TEXT");

                    b.Property<Guid>("ItemClientId")
                        .HasColumnType("TEXT");

                    b.HasKey("SessionClientId", "ItemClientId");

                    b.ToTable("CompletedItems");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.ImportedRecord", b =>
                {
                    b.Property<Guid>("ClientId")
                        .HasColumnType("TEXT");

                    b.HasKey("ClientId");

                    b.ToTable("ImportedRecords");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.InstanceMetadata", b =>
                {
                    b.Property<string>("SingletonKey")
                        .HasColumnType("TEXT");

                    b.Property<string>("AppearanceOverrideRawValue")
                        .HasColumnType("TEXT");

                    b.Property<string>("BaseUrlString")
                        .HasColumnType("TEXT");

                    b.Property<long?>("CurrentUserId")
                        .HasColumnType("INTEGER");

                    b.Property<string>("DefaultSdrfSchemaOverride")
                        .HasColumnType("TEXT");

                    b.Property<string>("Email")
                        .HasColumnType("TEXT");

                    b.Property<string>("FirstName")
                        .HasColumnType("TEXT");

                    b.Property<bool>("IsForceOffline")
                        .HasColumnType("INTEGER");

                    b.Property<bool>("IsStaff")
                        .HasColumnType("INTEGER");

                    b.Property<string>("LastName")
                        .HasColumnType("TEXT");

                    b.Property<string>("TranscriptionEngineOverrideRawValue")
                        .HasColumnType("TEXT");

                    b.Property<string>("Username")
                        .HasColumnType("TEXT");

                    b.HasKey("SingletonKey");

                    b.ToTable("InstanceMetadata");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.OutboxEntry", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("TEXT");

                    b.Property<long>("CreatedAt")
                        .HasColumnType("INTEGER");

                    b.Property<string>("LastError")
                        .HasColumnType("TEXT");

                    b.Property<string>("OperationType")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("TEXT");

                    b.Property<string>("PayloadJson")
                        .IsRequired()
                        .HasColumnType("TEXT");

                    b.Property<Guid>("RelatedClientId")
                        .HasColumnType("TEXT");

                    b.Property<int>("RetryCount")
                        .HasColumnType("INTEGER");

                    b.Property<int>("Sequence")
                        .HasColumnType("INTEGER");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("TEXT");

                    b.HasKey("Id");

                    b.HasIndex("RelatedClientId");

                    b.HasIndex("Status", "Sequence");

                    b.ToTable("OutboxEntries");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedProtocolSection", b =>
                {
                    b.HasOne("Cupcake.Core.Notebooks.Entities.CachedProtocol", "Protocol")
                        .WithMany("Sections")
                        .HasForeignKey("ProtocolClientId")
                        .OnDelete(DeleteBehavior.Cascade);

                    b.Navigation("Protocol");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedProtocolStep", b =>
                {
                    b.HasOne("Cupcake.Core.Notebooks.Entities.CachedProtocolSection", "Section")
                        .WithMany("Steps")
                        .HasForeignKey("SectionClientId")
                        .OnDelete(DeleteBehavior.Cascade);

                    b.Navigation("Section");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedProtocol", b =>
                {
                    b.Navigation("Sections");
                });

            modelBuilder.Entity("Cupcake.Core.Notebooks.Entities.CachedProtocolSection", b =>
                {
                    b.Navigation("Steps");
                });
#pragma warning restore 612, 618
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cupcake.Core.Notebooks.Migrations
{
    public partial class InitialNotebook : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AnnotationFolders",
                columns: table => new
                {
                    ServerId = table.Column<long>(type: "INTEGER", nullable: false),
                    FolderName = table.Column<string>(type: "TEXT", nullable: false),
                    ParentFolderServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    SessionServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    ChildFoldersCount = table.Column<int>(type: "INTEGER", nullable: false),
                    AnnotationsCount = table.Column<int>(type: "INTEGER", nullable: false),
                    CanEdit = table.Column<bool>(type: "INTEGER", nullable: false),
                    CanDelete = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AnnotationFolders", x => x.ServerId);
                });

            migrationBuilder.CreateTable(
                name: "FavouriteMetadataOptions",
                columns: table => new
                {
                    ClientId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    Type = table.Column<string>(type: "TEXT", nullable: false),
                    Value = table.Column<string>(type: "TEXT", nullable: true),
                    DisplayValue = table.Column<string>(type: "TEXT", nullable: true),
                    UserId = table.Column<long>(type: "INTEGER", nullable: true),
                    UserUsername = table.Column<string>(type: "TEXT", nullable: true),
                    LabGroupId = table.Column<long>(type: "INTEGER", nullable: true),
                    LabGroupName = table.Column<string>(type: "TEXT", nullable: true),
                    IsGlobal = table.Column<bool>(type: "INTEGER", nullable: false),
                    PendingDeletion = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FavouriteMetadataOptions", x => x.ClientId);
                });

            migrationBuilder.CreateTable(
                name: "FolderAnnotations",
                columns: table => new
                {
                    ServerId = table.Column<long>(type: "INTEGER", nullable: false),
                    FolderServerId = table.Column<long>(type: "INTEGER", nullable: false),
                    AnnotationText = table.Column<string>(type: "TEXT", nullable: false),
                    AnnotationType = table.Column<string>(type: "TEXT", nullable: false),
                    Transcribed = table.Column<bool>(type: "INTEGER", nullable: false),
                    Transcription = table.Column<string>(type: "TEXT", nullable: true),
                    Language = table.Column<string>(type: "TEXT", nullable: true),
                    Translation = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FolderAnnotations", x => x.ServerId);
                });

            migrationBuilder.CreateTable(
                name: "InstanceMetadata",
                columns: table => new
                {
                    SingletonKey = table.Column<string>(type: "TEXT", nullable: false),
                    CurrentUserId = table.Column<long>(type: "INTEGER", nullable: true),
                    IsStaff = table.Column<bool>(type: "INTEGER", nullable: false),
                    BaseUrlString = table.Column<string>(type: "TEXT", nullable: true),
                    Username = table.Column<string>(type: "TEXT", nullable: true),
                    Email = table.Column<string>(type: "TEXT", nullable: true),
                    FirstName = table.Column<string>(type: "TEXT", nullable: true),
                    LastName = table.Column<string>(type: "TEXT", nullable: true),
                    IsForceOffline = table.Column<bool>(type: "INTEGER", nullable: false),
                    AppearanceOverrideRawValue = table.Column<string>(type: "TEXT", nullable: true),
                    TranscriptionEngineOverrideRawValue = table.Column<string>(type: "TEXT", nullable: true),
                    DefaultSdrfSchemaOverride = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InstanceMetadata", x => x.SingletonKey);
                });

            migrationBuilder.CreateTable(
                name: "InstrumentJobAnnotations",
                columns: table => new
                {
                    ServerId = table.Column<long>(type: "INTEGER", nullable: false),
                    InstrumentJobClientId = table.Column<Guid>(type: "TEXT", nullable: false),
                    AnnotationText = table.Column<string>(type: "TEXT", nullable: true),
                    AnnotationType = table.Column<string>(type: "TEXT", nullable: true),
                    Role = table.Column<string>(type: "TEXT", nullable: false),
                    Order = table.Column<int>(type: "INTEGER", nullable: false),
                    InstrumentUsageServerId = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InstrumentJobAnnotations", x => x.ServerId);
                });

            migrationBuilder.CreateTable(
                name: "InstrumentJobNotes",
                columns: table => new
                {
                    ClientId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    AnnotationServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    InstrumentJobClientId = table.Column<Guid>(type: "TEXT", nullable: false),
                    AnnotationText = table.Column<string>(type: "TEXT", nullable: false),
                    AnnotationType = table.Column<string>(type: "TEXT", nullable: false),
                    Role = table.Column<string>(type: "TEXT", nullable: false),
                    Order = table.Column<int>(type: "INTEGER", nullable: false),
                    AuthorUsername = table.Column<string>(type: "TEXT", nullable: true),
                    Transcription = table.Column<string>(type: "TEXT", nullable: true),
                    Language = table.Column<string>(type: "TEXT", nullable: true),
                    Translation = table.Column<string>(type: "TEXT", nullable: true),
                    Transcribed = table.Column<bool>(type: "INTEGER", nullable: false),
                    PendingFileName = table.Column<string>(type: "TEXT", nullable: true),
                    HasFile = table.Column<bool>(type: "INTEGER", nullable: false),
                    Scratched = table.Column<bool>(type: "INTEGER", nullable: false),
                    CanEdit = table.Column<bool>(type: "INTEGER", nullable: false),
                    CanDelete = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InstrumentJobNotes", x => x.ClientId);
                });

            migrationBuilder.CreateTable(
                name: "InstrumentJobs",
                columns: table => new
                {
                    ClientId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    JobName = table.Column<string>(type: "TEXT", nullable: true),
                    JobType = table.Column<string>(type: "TEXT", nullable: false),
                    Status = table.Column<string>(type: "TEXT", nullable: false),
                    ProjectClientId = table.Column<Guid>(type: "TEXT", nullable: true),
                    InstrumentServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    SubmittedAt = table.Column<string>(type: "TEXT", nullable: true),
                    CompletedAt = table.Column<string>(type: "TEXT", nullable: true),
                    MetadataTableServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    LabGroupServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    StaffServerIds = table.Column<string>(type: "TEXT", nullable: false),
                    StaffUsernames = table.Column<string>(type: "TEXT", nullable: false),
                    CanEditStaffOnlyColumns = table.Column<bool>(type: "INTEGER", nullable: false),
                    Funder = table.Column<string>(type: "TEXT", nullable: true),
                    CostCenter = table.Column<string>(type: "TEXT", nullable: true),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    OwnerServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    OwnerUsername = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InstrumentJobs", x => x.ClientId);
                });

            migrationBuilder.CreateTable(
                name: "Instruments",
                columns: table => new
                {
                    ServerId = table.Column<long>(type: "INTEGER", nullable: false),
                    InstrumentName = table.Column<string>(type: "TEXT", nullable: false),
                    InstrumentDescription = table.Column<string>(type: "TEXT", nullable: true),
                    Enabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    AcceptsBookings = table.Column<bool>(type: "INTEGER", nullable: false),
                    AllowOverlappingBookings = table.Column<bool>(type: "INTEGER", nullable: false),
                    MaintenanceOverdue = table.Column<bool>(type: "INTEGER", nullable: false),
                    MetadataTableServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    OwnerServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    IsVaulted = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    MissingSince = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Instruments", x => x.ServerId);
                });

            migrationBuilder.CreateTable(
                name: "InstrumentUsages",
                columns: table => new
                {
                    ClientId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    InstrumentServerId = table.Column<long>(type: "INTEGER", nullable: false),
                    InstrumentName = table.Column<string>(type: "TEXT", nullable: false),
                    TimeStarted = table.Column<string>(type: "TEXT", nullable: true),
                    TimeEnded = table.Column<string>(type: "TEXT", nullable: true),
                    UsageDescription = table.Column<string>(type: "TEXT", nullable: false),
                    Approved = table.Column<bool>(type: "INTEGER", nullable: false),
                    Maintenance = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InstrumentUsages", x => x.ClientId);
                });

            migrationBuilder.CreateTable(
                name: "LabGroups",
                columns: table => new
                {
                    ServerId = table.Column<long>(type: "INTEGER", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    GroupDescription = table.Column<string>(type: "TEXT", nullable: true),
                    ParentGroupServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    FullPathNames = table.Column<string>(type: "TEXT", nullable: false),
                    CreatorServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    CreatorName = table.Column<string>(type: "TEXT", nullable: true),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                    AllowMemberInvites = table.Column<bool>(type: "INTEGER", nullable: false),
                    AllowProcessJobs = table.Column<bool>(type: "INTEGER", nullable: false),
                    MemberCount = table.Column<int>(type: "INTEGER", nullable: false),
                    SubGroupsCount = table.Column<int>(type: "INTEGER", nullable: false),
                    IsCreator = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsMember = table.Column<bool>(type: "INTEGER", nullable: false),
                    CanInvite = table.Column<bool>(type: "INTEGER", nullable: false),
                    CanManage = table.Column<bool>(type: "INTEGER", nullable: false),
                    CanProcessJobs = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LabGroups", x => x.ServerId);
                });

            migrationBuilder.CreateTable(
                name: "MaintenanceLogs",
                columns: table => new
                {
                    ServerId = table.Column<long>(type: "INTEGER", nullable: false),
                    InstrumentServerId = table.Column<long>(type: "INTEGER", nullable: false),
                    InstrumentName = table.Column<string>(type: "TEXT", nullable: false),
                    MaintenanceDate = table.Column<string>(type: "TEXT", nullable: true),
                    MaintenanceType = table.Column<string>(type: "TEXT", nullable: false),
                    Status = table.Column<string>(type: "TEXT", nullable: false),
                    MaintenanceDescription = table.Column<string>(type: "TEXT", nullable: true),
                    MaintenanceNotes = table.Column<string>(type: "TEXT", nullable: true),
                    IsTemplate = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MaintenanceLogs", x => x.ServerId);
                });

            migrationBuilder.CreateTable(
                name: "MetadataColumns",
                columns: table => new
                {
                    ServerId = table.Column<long>(type: "INTEGER", nullable: false),
                    MetadataTableServerId = table.Column<long>(type: "INTEGER", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    DisplayName = table.Column<string>(type: "TEXT", nullable: true),
                    Type = table.Column<string>(type: "TEXT", nullable: false),
                    ColumnPosition = table.Column<int>(type: "INTEGER", nullable: false),
                    Value = table.Column<string>(type: "TEXT", nullable: true),
                    NotApplicable = table.Column<bool>(type: "INTEGER", nullable: false),
                    NotAvailable = table.Column<bool>(type: "INTEGER", nullable: false),
                    Mandatory = table.Column<bool>(type: "INTEGER", nullable: false),
                    Hidden = table.Column<bool>(type: "INTEGER", nullable: false),
                    Readonly = table.Column<bool>(type: "INTEGER", nullable: false),
                    OntologyType = table.Column<string>(type: "TEXT", nullable: true),
                    OntologyOptions = table.Column<string>(type: "TEXT", nullable: false),
                    PossibleDefaultValues = table.Column<string>(type: "TEXT", nullable: false),
                    ValidatorsJson = table.Column<string>(type: "TEXT", nullable: true),
                    InputType = table.Column<string>(type: "TEXT", nullable: true),
                    Units = table.Column<string>(type: "TEXT", nullable: false),
                    CustomValidationRulesJson = table.Column<string>(type: "TEXT", nullable: true),
                    StaffOnly = table.Column<bool>(type: "INTEGER", nullable: false),
                    Modifiers = table.Column<string>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MetadataColumns", x => x.ServerId);
                });

            migrationBuilder.CreateTable(
                name: "MetadataTables",
                columns: table => new
                {
                    ServerId = table.Column<long>(type: "INTEGER", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    TableDescription = table.Column<string>(type: "TEXT", nullable: true),
                    SampleCount = table.Column<int>(type: "INTEGER", nullable: false),
                    Version = table.Column<string>(type: "TEXT", nullable: false),
                    OwnerUsername = table.Column<string>(type: "TEXT", nullable: true),
                    LabGroupName = table.Column<string>(type: "TEXT", nullable: true),
                    IsPublished = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsLocked = table.Column<bool>(type: "INTEGER", nullable: false),
                    CanEdit = table.Column<bool>(type: "INTEGER", nullable: false),
                    InstrumentJobClientId = table.Column<Guid>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MetadataTables", x => x.ServerId);
                });

            migrationBuilder.CreateTable(
                name: "MetadataTableTemplates",
                columns: table => new
                {
                    ServerId = table.Column<long>(type: "INTEGER", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    TemplateDescription = table.Column<string>(type: "TEXT", nullable: true),
                    OwnerUsername = table.Column<string>(type: "TEXT", nullable: true),
                    Visibility = table.Column<string>(type: "TEXT", nullable: false),
                    IsDefault = table.Column<bool>(type: "INTEGER", nullable: false),
                    ColumnCount = table.Column<int>(type: "INTEGER", nullable: false),
                    LabGroupServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    CanEdit = table.Column<bool>(type: "INTEGER", nullable: false),
                    CanDelete = table.Column<bool>(type: "INTEGER", nullable: false),
                    SchemaNames = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MetadataTableTemplates", x => x.ServerId);
                });

            migrationBuilder.CreateTable(
                name: "OutboxEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    OperationType = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    PayloadJson = table.Column<string>(type: "TEXT", nullable: false),
                    RelatedClientId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    RetryCount = table.Column<int>(type: "INTEGER", nullable: false),
                    LastError = table.Column<string>(type: "TEXT", nullable: true),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    Sequence = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OutboxEntries", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Projects",
                columns: table => new
                {
                    ClientId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    ProjectName = table.Column<string>(type: "TEXT", nullable: false),
                    ProjectDescription = table.Column<string>(type: "TEXT", nullable: true),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    MissingSince = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Projects", x => x.ClientId);
                });

            migrationBuilder.CreateTable(
                name: "ProtocolRatings",
                columns: table => new
                {
                    ProtocolServerId = table.Column<long>(type: "INTEGER", nullable: false),
                    ServerId = table.Column<long>(type: "INTEGER", nullable: false),
                    ComplexityRating = table.Column<int>(type: "INTEGER", nullable: false),
                    DurationRating = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProtocolRatings", x => x.ProtocolServerId);
                });

            migrationBuilder.CreateTable(
                name: "Protocols",
                columns: table => new
                {
                    ClientId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    ProtocolTitle = table.Column<string>(type: "TEXT", nullable: false),
                    ProtocolDescription = table.Column<string>(type: "TEXT", nullable: true),
                    Enabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsLocallyAuthored = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    MissingSince = table.Column<long>(type: "INTEGER", nullable: true),
                    OwnerServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    EditorServerIds = table.Column<string>(type: "TEXT", nullable: false),
                    ViewerServerIds = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Protocols", x => x.ClientId);
                });

            migrationBuilder.CreateTable(
                name: "ReagentActions",
                columns: table => new
                {
                    ClientId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    StoredReagentClientId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ActionType = table.Column<string>(type: "TEXT", nullable: false),
                    Quantity = table.Column<double>(type: "REAL", nullable: false),
                    Notes = table.Column<string>(type: "TEXT", nullable: true),
                    SessionServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    StepServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    StepReagentServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReagentActions", x => x.ClientId);
                });

            migrationBuilder.CreateTable(
                name: "Reagents",
                columns: table => new
                {
                    ClientId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    Unit = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    MissingSince = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Reagents", x => x.ClientId);
                });

            migrationBuilder.CreateTable(
                name: "ReagentSubscriptions",
                columns: table => new
                {
                    StoredReagentServerId = table.Column<long>(type: "INTEGER", nullable: false),
                    ServerId = table.Column<long>(type: "INTEGER", nullable: false),
                    NotifyOnLowStock = table.Column<bool>(type: "INTEGER", nullable: false),
                    NotifyOnExpiry = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReagentSubscriptions", x => x.StoredReagentServerId);
                });

            migrationBuilder.CreateTable(
                name: "RecordAuthors",
                columns: table => new
                {
                    Kind = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    RecordServerId = table.Column<long>(type: "INTEGER", nullable: false),
                    AuthorServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    AuthorUsername = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecordAuthors", x => new { x.Kind, x.RecordServerId });
                });

            migrationBuilder.CreateTable(
                name: "SamplePools",
                columns: table => new
                {
                    ServerId = table.Column<long>(type: "INTEGER", nullable: false),
                    MetadataTableServerId = table.Column<long>(type: "INTEGER", nullable: false),
                    PoolName = table.Column<string>(type: "TEXT", nullable: false),
                    PoolDescription = table.Column<string>(type: "TEXT", nullable: true),
                    PooledOnlySamples = table.Column<string>(type: "TEXT", nullable: false),
                    PooledAndIndependentSamples = table.Column<string>(type: "TEXT", nullable: false),
                    IsReference = table.Column<bool>(type: "INTEGER", nullable: false),
                    SdrfValue = table.Column<string>(type: "TEXT", nullable: true),
                    TotalSamples = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SamplePools", x => x.ServerId);
                });

            migrationBuilder.CreateTable(
                name: "SessionAnnotationMetadataLinks",
                columns: table => new
                {
                    SessionAnnotationClientId = table.Column<Guid>(type: "TEXT", nullable: false),
                    MetadataTableServerId = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SessionAnnotationMetadataLinks", x => x.SessionAnnotationClientId);
                });

            migrationBuilder.CreateTable(
                name: "SessionAnnotations",
                columns: table => new
                {
                    ClientId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    SessionClientId = table.Column<Guid>(type: "TEXT", nullable: false),
                    AnnotationText = table.Column<string>(type: "TEXT", nullable: false),
                    AnnotationType = table.Column<string>(type: "TEXT", nullable: false),
                    Order = table.Column<int>(type: "INTEGER", nullable: false),
                    Transcription = table.Column<string>(type: "TEXT", nullable: true),
                    Language = table.Column<string>(type: "TEXT", nullable: true),
                    Translation = table.Column<string>(type: "TEXT", nullable: true),
                    PendingFileName = table.Column<string>(type: "TEXT", nullable: true),
                    Scratched = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SessionAnnotations", x => x.ClientId);
                });

            migrationBuilder.CreateTable(
                name: "Sessions",
                columns: table => new
                {
                    ClientId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    UniqueId = table.Column<string>(type: "TEXT", nullable: true),
                    Name = table.Column<string>(type: "TEXT", nullable: true),
                    Enabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsRunning = table.Column<bool>(type: "INTEGER", nullable: true),
                    Status = table.Column<string>(type: "TEXT", nullable: false),
                    ProjectServerIds = table.Column<string>(type: "TEXT", nullable: true),
                    ProtocolServerIds = table.Column<string>(type: "TEXT", nullable: false),
                    ProtocolClientIds = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    LastViewedStepClientId = table.Column<Guid>(type: "TEXT", nullable: true),
                    OwnerServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    EditorServerIds = table.Column<string>(type: "TEXT", nullable: false),
                    ViewerServerIds = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Sessions", x => x.ClientId);
                });

            migrationBuilder.CreateTable(
                name: "StepAnnotations",
                columns: table => new
                {
                    ClientId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    SessionClientId = table.Column<Guid>(type: "TEXT", nullable: false),
                    StepClientId = table.Column<Guid>(type: "TEXT", nullable: false),
                    AnnotationText = table.Column<string>(type: "TEXT", nullable: false),
                    AnnotationType = table.Column<string>(type: "TEXT", nullable: false),
                    Order = table.Column<int>(type: "INTEGER", nullable: false),
                    Transcription = table.Column<string>(type: "TEXT", nullable: true),
                    Language = table.Column<string>(type: "TEXT", nullable: true),
                    Translation = table.Column<string>(type: "TEXT", nullable: true),
                    PendingFileName = table.Column<string>(type: "TEXT", nullable: true),
                    Scratched = table.Column<bool>(type: "INTEGER", nullable: false),
                    InstrumentUsageServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    CreatedAt = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StepAnnotations", x => x.ClientId);
                });

            migrationBuilder.CreateTable(
                name: "StepReagents",
                columns: table => new
                {
                    ClientId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    StepClientId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ReagentClientId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Quantity = table.Column<double>(type: "REAL", nullable: false),
                    Scalable = table.Column<bool>(type: "INTEGER", nullable: false),
                    ScalableFactor = table.Column<double>(type: "REAL", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StepReagents", x => x.ClientId);
                });

            migrationBuilder.CreateTable(
                name: "StepVariations",
                columns: table => new
                {
                    ServerId = table.Column<long>(type: "INTEGER", nullable: false),
                    StepServerId = table.Column<long>(type: "INTEGER", nullable: false),
                    SessionServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    VariationDescription = table.Column<string>(type: "TEXT", nullable: false),
                    VariationDuration = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StepVariations", x => x.ServerId);
                });

            migrationBuilder.CreateTable(
                name: "StorageObjects",
                columns: table => new
                {
                    ServerId = table.Column<long>(type: "INTEGER", nullable: false),
                    ObjectType = table.Column<string>(type: "TEXT", nullable: false),
                    ObjectName = table.Column<string>(type: "TEXT", nullable: false),
                    ObjectDescription = table.Column<string>(type: "TEXT", nullable: true),
                    StoredAtServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    AccessLabGroups = table.Column<string>(type: "TEXT", nullable: false),
                    PngBase64 = table.Column<string>(type: "TEXT", nullable: true),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StorageObjects", x => x.ServerId);
                });

            migrationBuilder.CreateTable(
                name: "StoredReagentAnnotations",
                columns: table => new
                {
                    ServerId = table.Column<long>(type: "INTEGER", nullable: false),
                    StoredReagentServerId = table.Column<long>(type: "INTEGER", nullable: false),
                    FolderServerId = table.Column<long>(type: "INTEGER", nullable: false),
                    FolderName = table.Column<string>(type: "TEXT", nullable: false),
                    AnnotationText = table.Column<string>(type: "TEXT", nullable: false),
                    AnnotationType = table.Column<string>(type: "TEXT", nullable: false),
                    Scratched = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StoredReagentAnnotations", x => x.ServerId);
                });

            migrationBuilder.CreateTable(
                name: "StoredReagents",
                columns: table => new
                {
                    ClientId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    ReagentServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    ReagentClientId = table.Column<Guid>(type: "TEXT", nullable: true),
                    ReagentName = table.Column<string>(type: "TEXT", nullable: true),
                    ReagentUnit = table.Column<string>(type: "TEXT", nullable: true),
                    StorageObjectServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    StorageObjectName = table.Column<string>(type: "TEXT", nullable: true),
                    Quantity = table.Column<double>(type: "REAL", nullable: false),
                    CurrentQuantity = table.Column<double>(type: "REAL", nullable: false),
                    Barcode = table.Column<string>(type: "TEXT", nullable: true),
                    ExpirationDate = table.Column<string>(type: "TEXT", nullable: true),
                    LowStockThreshold = table.Column<double>(type: "REAL", nullable: true),
                    MolecularWeight = table.Column<double>(type: "REAL", nullable: true),
                    Notes = table.Column<string>(type: "TEXT", nullable: true),
                    Shareable = table.Column<bool>(type: "INTEGER", nullable: false),
                    AccessAll = table.Column<bool>(type: "INTEGER", nullable: false),
                    AccessUsers = table.Column<string>(type: "TEXT", nullable: false),
                    AccessLabGroups = table.Column<string>(type: "TEXT", nullable: false),
                    NotifyOnLowStock = table.Column<bool>(type: "INTEGER", nullable: false),
                    PngBase64 = table.Column<string>(type: "TEXT", nullable: true),
                    MetadataTableServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    MissingSince = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StoredReagents", x => x.ClientId);
                });

            migrationBuilder.CreateTable(
                name: "TimeKeepers",
                columns: table => new
                {
                    ClientId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    SessionClientId = table.Column<Guid>(type: "TEXT", nullable: false),
                    StepClientId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Started = table.Column<bool>(type: "INTEGER", nullable: false),
                    StartTime = table.Column<string>(type: "TEXT", nullable: true),
                    CurrentDuration = table.Column<int>(type: "INTEGER", nullable: false),
                    OriginalDuration = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TimeKeepers", x => x.ClientId);
                });

            migrationBuilder.CreateTable(
                name: "TranscriptionJobs",
                columns: table => new
                {
                    AnnotationClientId = table.Column<Guid>(type: "TEXT", nullable: false),
                    AudioFileName = table.Column<string>(type: "TEXT", nullable: false),
                    LanguageCode = table.Column<string>(type: "TEXT", nullable: false),
                    EngineKind = table.Column<string>(type: "TEXT", nullable: false),
                    VocabularyJson = table.Column<string>(type: "TEXT", nullable: false),
                    SpokenFormsJson = table.Column<string>(type: "TEXT", nullable: false),
                    TranslateToEnglish = table.Column<bool>(type: "INTEGER", nullable: false),
                    ClipDurationSeconds = table.Column<double>(type: "REAL", nullable: false),
                    State = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    Attempts = table.Column<int>(type: "INTEGER", nullable: false),
                    LastError = table.Column<string>(type: "TEXT", nullable: true),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TranscriptionJobs", x => x.AnnotationClientId);
                });

            migrationBuilder.CreateTable(
                name: "TranscriptionTerms",
                columns: table => new
                {
                    ClientId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    Text = table.Column<string>(type: "TEXT", nullable: false),
                    SpokenForm = table.Column<string>(type: "TEXT", nullable: false),
                    Scope = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    ProjectClientId = table.Column<Guid>(type: "TEXT", nullable: true),
                    ProjectServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    ProtocolClientId = table.Column<Guid>(type: "TEXT", nullable: true),
                    ProtocolServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    CanEdit = table.Column<bool>(type: "INTEGER", nullable: false),
                    PendingDeletion = table.Column<bool>(type: "INTEGER", nullable: false),
                    PendingUpdate = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TranscriptionTerms", x => x.ClientId);
                });

            migrationBuilder.CreateTable(
                name: "ProtocolSections",
                columns: table => new
                {
                    ClientId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    SectionDescription = table.Column<string>(type: "TEXT", nullable: true),
                    Order = table.Column<int>(type: "INTEGER", nullable: false),
                    SectionDuration = table.Column<int>(type: "INTEGER", nullable: true),
                    ProtocolClientId = table.Column<Guid>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProtocolSections", x => x.ClientId);
                    table.ForeignKey(
                        name: "FK_ProtocolSections_Protocols_ProtocolClientId",
                        column: x => x.ProtocolClientId,
                        principalTable: "Protocols",
                        principalColumn: "ClientId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ProtocolSteps",
                columns: table => new
                {
                    ClientId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ServerId = table.Column<long>(type: "INTEGER", nullable: true),
                    StepDescription = table.Column<string>(type: "TEXT", nullable: false),
                    Order = table.Column<int>(type: "INTEGER", nullable: false),
                    StepDuration = table.Column<int>(type: "INTEGER", nullable: true),
                    SectionClientId = table.Column<Guid>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProtocolSteps", x => x.ClientId);
                    table.ForeignKey(
                        name: "FK_ProtocolSteps_ProtocolSections_SectionClientId",
                        column: x => x.SectionClientId,
                        principalTable: "ProtocolSections",
                        principalColumn: "ClientId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AnnotationFolders_SessionServerId",
                table: "AnnotationFolders",
                column: "SessionServerId");

            migrationBuilder.CreateIndex(
                name: "IX_FavouriteMetadataOptions_ServerId",
                table: "FavouriteMetadataOptions",
                column: "ServerId");

            migrationBuilder.CreateIndex(
                name: "IX_FolderAnnotations_FolderServerId",
                table: "FolderAnnotations",
                column: "FolderServerId");

            migrationBuilder.CreateIndex(
                name: "IX_InstrumentJobAnnotations_InstrumentJobClientId",
                table: "InstrumentJobAnnotations",
                column: "InstrumentJobClientId");

            migrationBuilder.CreateIndex(
                name: "IX_InstrumentJobNotes_InstrumentJobClientId",
                table: "InstrumentJobNotes",
                column: "InstrumentJobClientId");

            migrationBuilder.CreateIndex(
                name: "IX_InstrumentJobNotes_ServerId",
                table: "InstrumentJobNotes",
                column: "ServerId");

            migrationBuilder.CreateIndex(
                name: "IX_InstrumentJobs_ServerId",
                table: "InstrumentJobs",
                column: "ServerId");

            migrationBuilder.CreateIndex(
                name: "IX_InstrumentUsages_InstrumentServerId",
                table: "InstrumentUsages",
                column: "InstrumentServerId");

            migrationBuilder.CreateIndex(
                name: "IX_InstrumentUsages_ServerId",
                table: "InstrumentUsages",
                column: "ServerId");

            migrationBuilder.CreateIndex(
                name: "IX_MaintenanceLogs_InstrumentServerId",
                table: "MaintenanceLogs",
                column: "InstrumentServerId");

            migrationBuilder.CreateIndex(
                name: "IX_MetadataColumns_MetadataTableServerId",
                table: "MetadataColumns",
                column: "MetadataTableServerId");

            migrationBuilder.CreateIndex(
                name: "IX_MetadataTables_InstrumentJobClientId",
                table: "MetadataTables",
                column: "InstrumentJobClientId");

            migrationBuilder.CreateIndex(
                name: "IX_OutboxEntries_RelatedClientId",
                table: "OutboxEntries",
                column: "RelatedClientId");

            migrationBuilder.CreateIndex(
                name: "IX_OutboxEntries_Status_Sequence",
                table: "OutboxEntries",
                columns: new[] { "Status", "Sequence" });

            migrationBuilder.CreateIndex(
                name: "IX_Projects_ServerId",
                table: "Projects",
                column: "ServerId");

            migrationBuilder.CreateIndex(
                name: "IX_Protocols_ServerId",
                table: "Protocols",
                column: "ServerId");

            migrationBuilder.CreateIndex(
                name: "IX_ProtocolSections_ProtocolClientId",
                table: "ProtocolSections",
                column: "ProtocolClientId");

            migrationBuilder.CreateIndex(
                name: "IX_ProtocolSections_ServerId",
                table: "ProtocolSections",
                column: "ServerId");

            migrationBuilder.CreateIndex(
                name: "IX_ProtocolSteps_SectionClientId",
                table: "ProtocolSteps",
                column: "SectionClientId");

            migrationBuilder.CreateIndex(
                name: "IX_ProtocolSteps_ServerId",
                table: "ProtocolSteps",
                column: "ServerId");

            migrationBuilder.CreateIndex(
                name: "IX_ReagentActions_ServerId",
                table: "ReagentActions",
                column: "ServerId");

            migrationBuilder.CreateIndex(
                name: "IX_ReagentActions_StoredReagentClientId",
                table: "ReagentActions",
                column: "StoredReagentClientId");

            migrationBuilder.CreateIndex(
                name: "IX_Reagents_ServerId",
                table: "Reagents",
                column: "ServerId");

            migrationBuilder.CreateIndex(
                name: "IX_SamplePools_MetadataTableServerId",
                table: "SamplePools",
                column: "MetadataTableServerId");

            migrationBuilder.CreateIndex(
                name: "IX_SessionAnnotations_ServerId",
                table: "SessionAnnotations",
                column: "ServerId");

            migrationBuilder.CreateIndex(
                name: "IX_SessionAnnotations_SessionClientId",
                table: "SessionAnnotations",
                column: "SessionClientId");

            migrationBuilder.CreateIndex(
                name: "IX_Sessions_ServerId",
                table: "Sessions",
                column: "ServerId");

            migrationBuilder.CreateIndex(
                name: "IX_StepAnnotations_ServerId",
                table: "StepAnnotations",
                column: "ServerId");

            migrationBuilder.CreateIndex(
                name: "IX_StepAnnotations_SessionClientId",
                table: "StepAnnotations",
                column: "SessionClientId");

            migrationBuilder.CreateIndex(
                name: "IX_StepAnnotations_StepClientId",
                table: "StepAnnotations",
                column: "StepClientId");

            migrationBuilder.CreateIndex(
                name: "IX_StepReagents_ServerId",
                table: "StepReagents",
                column: "ServerId");

            migrationBuilder.CreateIndex(
                name: "IX_StepReagents_StepClientId",
                table: "StepReagents",
                column: "StepClientId");

            migrationBuilder.CreateIndex(
                name: "IX_StepVariations_StepServerId",
                table: "StepVariations",
                column: "StepServerId");

            migrationBuilder.CreateIndex(
                name: "IX_StorageObjects_StoredAtServerId",
                table: "StorageObjects",
                column: "StoredAtServerId");

            migrationBuilder.CreateIndex(
                name: "IX_StoredReagentAnnotations_StoredReagentServerId",
                table: "StoredReagentAnnotations",
                column: "StoredReagentServerId");

            migrationBuilder.CreateIndex(
                name: "IX_StoredReagents_Barcode",
                table: "StoredReagents",
                column: "Barcode");

            migrationBuilder.CreateIndex(
                name: "IX_StoredReagents_ServerId",
                table: "StoredReagents",
                column: "ServerId");

            migrationBuilder.CreateIndex(
                name: "IX_StoredReagents_StorageObjectServerId",
                table: "StoredReagents",
                column: "StorageObjectServerId");

            migrationBuilder.CreateIndex(
                name: "IX_TimeKeepers_ServerId",
                table: "TimeKeepers",
                column: "ServerId");

            migrationBuilder.CreateIndex(
                name: "IX_TimeKeepers_SessionClientId",
                table: "TimeKeepers",
                column: "SessionClientId");

            migrationBuilder.CreateIndex(
                name: "IX_TranscriptionTerms_ServerId",
                table: "TranscriptionTerms",
                column: "ServerId");
        }
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AnnotationFolders");

            migrationBuilder.DropTable(
                name: "FavouriteMetadataOptions");

            migrationBuilder.DropTable(
                name: "FolderAnnotations");

            migrationBuilder.DropTable(
                name: "InstanceMetadata");

            migrationBuilder.DropTable(
                name: "InstrumentJobAnnotations");

            migrationBuilder.DropTable(
                name: "InstrumentJobNotes");

            migrationBuilder.DropTable(
                name: "InstrumentJobs");

            migrationBuilder.DropTable(
                name: "Instruments");

            migrationBuilder.DropTable(
                name: "InstrumentUsages");

            migrationBuilder.DropTable(
                name: "LabGroups");

            migrationBuilder.DropTable(
                name: "MaintenanceLogs");

            migrationBuilder.DropTable(
                name: "MetadataColumns");

            migrationBuilder.DropTable(
                name: "MetadataTables");

            migrationBuilder.DropTable(
                name: "MetadataTableTemplates");

            migrationBuilder.DropTable(
                name: "OutboxEntries");

            migrationBuilder.DropTable(
                name: "Projects");

            migrationBuilder.DropTable(
                name: "ProtocolRatings");

            migrationBuilder.DropTable(
                name: "ProtocolSteps");

            migrationBuilder.DropTable(
                name: "ReagentActions");

            migrationBuilder.DropTable(
                name: "Reagents");

            migrationBuilder.DropTable(
                name: "ReagentSubscriptions");

            migrationBuilder.DropTable(
                name: "RecordAuthors");

            migrationBuilder.DropTable(
                name: "SamplePools");

            migrationBuilder.DropTable(
                name: "SessionAnnotationMetadataLinks");

            migrationBuilder.DropTable(
                name: "SessionAnnotations");

            migrationBuilder.DropTable(
                name: "Sessions");

            migrationBuilder.DropTable(
                name: "StepAnnotations");

            migrationBuilder.DropTable(
                name: "StepReagents");

            migrationBuilder.DropTable(
                name: "StepVariations");

            migrationBuilder.DropTable(
                name: "StorageObjects");

            migrationBuilder.DropTable(
                name: "StoredReagentAnnotations");

            migrationBuilder.DropTable(
                name: "StoredReagents");

            migrationBuilder.DropTable(
                name: "TimeKeepers");

            migrationBuilder.DropTable(
                name: "TranscriptionJobs");

            migrationBuilder.DropTable(
                name: "TranscriptionTerms");

            migrationBuilder.DropTable(
                name: "ProtocolSections");

            migrationBuilder.DropTable(
                name: "Protocols");
        }
    }
}

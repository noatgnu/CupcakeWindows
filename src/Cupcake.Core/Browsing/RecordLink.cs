using Cupcake.Core.Editing;

namespace Cupcake.Core.Browsing;

public abstract record RecordLink
{
    private RecordLink()
    {
    }

    public bool OnlyHasOwnWindow => this is MetadataTable or Favourites or ColumnTemplates or MetadataTables or LabGroups or ProtocolsIoAccount or ProtocolStep or SessionStep;

    public sealed record Protocol(Guid ClientId) : RecordLink;

    public sealed record ProtocolStep(Guid StepClientId) : RecordLink;

    public sealed record Session(Guid ClientId) : RecordLink;

    public sealed record SessionStep(Guid SessionClientId, Guid StepClientId) : RecordLink;

    public sealed record Folder(long ServerId) : RecordLink;

    public sealed record Job(Guid ClientId) : RecordLink;

    public sealed record Project(Guid ClientId) : RecordLink;

    public sealed record Instrument(long ServerId) : RecordLink;

    public sealed record MaintenanceLog(long ServerId) : RecordLink;

    public sealed record MetadataTable(long ServerId) : RecordLink;

    public sealed record MetadataTables : RecordLink;

    public sealed record ProtocolsIoAccount : RecordLink;

    public sealed record LabGroups : RecordLink;

    public sealed record LabGroup(long ServerId) : RecordLink;

    public sealed record LabGroupPermissions(long ServerId) : RecordLink;

    public sealed record LabGroupInvitations : RecordLink;

    public sealed record SamplePools(long TableServerId) : RecordLink;

    public sealed record ServerTasks : RecordLink;

    public sealed record Favourites : RecordLink;

    public sealed record ColumnTemplates : RecordLink;

    public sealed record ColumnTemplateGroup(string ColumnName, string ColumnType) : RecordLink;

    public sealed record ColumnTemplateShares(long ServerId, string Name) : RecordLink;

    public sealed record ValidationReport(string TaskId, RecordEdit? Again = null) : RecordLink;

    public sealed record StoredReagent(Guid ClientId) : RecordLink;

    public sealed record Location(long ServerId) : RecordLink;
}

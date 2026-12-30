using Cupcake.Core.Networking.Dtos;

namespace Cupcake.Core.Sync;

public abstract record AttachSdrfEvent(string DocumentId, Guid JobClientId)
{
    public sealed record Succeeded(
        string DocumentId,
        Guid JobClientId,
        long JobServerId,
        string JobName,
        long TableServerId,
        string UploadedTsv,
        int UploadedSnapshotVersion,
        IReadOnlyList<MetadataColumnDto> Columns) : AttachSdrfEvent(DocumentId, JobClientId);

    public sealed record Failed(string DocumentId, Guid JobClientId, string Reason) : AttachSdrfEvent(DocumentId, JobClientId);

    public sealed record Requeued(string DocumentId, Guid JobClientId, string JobName, Guid EntryId, int SnapshotVersion)
        : AttachSdrfEvent(DocumentId, JobClientId);

    public sealed record Discarded(string DocumentId, Guid JobClientId) : AttachSdrfEvent(DocumentId, JobClientId);
}

public sealed record AttachSdrfReupload(string TsvSnapshot, int SnapshotVersion, int SampleCount);

public delegate Task<AttachSdrfReupload?> AttachSdrfHandler(AttachSdrfEvent attachEvent);

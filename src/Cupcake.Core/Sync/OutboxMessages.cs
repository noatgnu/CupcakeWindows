namespace Cupcake.Core.Sync;

public static class OutboxMessages
{
    public const string ParentRejected = "Parent change was rejected";

    public const string StillProcessing =
        "The server is still saving an earlier copy of this change. It is checked again on the next sync.";

    public const string Unavailable =
        "What this change belongs to is no longer available to you. It may have been deleted, or you may no longer have access to it.";

    public const string MetadataConflict =
        "This metadata column changed on the server since your last sync. "
        + "Choose Keep Mine to overwrite the server, or Use Server to drop this local edit.";

    public const string AttachForbidden = "You do not have permission to attach metadata to this job.";

    public const string AttachTargetDeleted = "The target job or metadata table was deleted on the server.";
}

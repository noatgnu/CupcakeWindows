using Cupcake.Core.Notebooks.Entities;

namespace Cupcake.Core.Browsing;

internal sealed record JobRights(bool IsOwner, bool RunsJob, bool CanEdit, bool CanSubmit, bool CanCancel, bool CanAddNotes)
{
    private const string Draft = "draft";

    public static JobRights Of(CachedInstrumentJob job, Viewer viewer)
    {
        var isOwner = viewer.Owns(job.OwnerServerId);
        var runsJob = viewer.IsStaff
            || (viewer.UserId is { } user && job.StaffServerIds.Contains(user))
            || (job.LabGroupServerId is { } group && viewer.LabGroups.Contains(group));
        var isDraft = job.Status == Draft;
        var isSaved = job.ServerId is not null;
        return new JobRights(
            isOwner,
            runsJob,
            isSaved && (isDraft ? isOwner || viewer.IsStaff : runsJob),
            isSaved && isOwner && isDraft,
            isSaved && job.Status is not "completed" and not "cancelled" && (isOwner || runsJob),
            isOwner || runsJob);
    }
}

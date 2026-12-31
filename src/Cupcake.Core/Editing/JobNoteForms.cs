using Cupcake.Core.Browsing;
using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Networking;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Editing;

internal sealed class JobNoteForms(BrowseSource source, NoteForms notes)
{
    private const string Role = "role";
    private const string Requester = "user";
    private const string CoreStaff = "staff";

    public async Task<EditForm> AddAsync(RecordEdit.AddJobNote edit, CancellationToken cancellationToken)
    {
        var (job, rights) = await source.ReadAsync(
            async (context, viewer) =>
            {
                var row = await context.RequireAsync<CachedInstrumentJob>(edit.JobClientId, cancellationToken).ConfigureAwait(false);
                return (row, JobRights.Of(row, viewer));
            },
            cancellationToken).ConfigureAwait(false);
        var hasBothRoles = rights.IsOwner && rights.IsAssigned;
        var body = await notes.FieldAsync(edit.Input, cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = $"Add {NoteForms.LabelOf(edit.Input)}",
            SubmitLabel = "Save",
            Destination = Labels.JobName(job.JobName),
            Fields = hasBothRoles
                ? [new ChoiceField(Role, "Post as", [new FormOption(Requester, "Requester"), new FormOption(CoreStaff, "Core staff")], Requester) { IsRequired = true }, body]
                : [body],
            Submit = async (values, token) =>
            {
                var role = hasBothRoles ? values.Choice(Role)! : rights.IsOwner ? Requester : CoreStaff;
                await SaveAsync(edit, role, values, token).ConfigureAwait(false);
                return new EditResult();
            },
        };
    }

    private Task SaveAsync(RecordEdit.AddJobNote edit, string role, FormValues values, CancellationToken cancellationToken) =>
        notes.KeepAsync(
            edit.Input,
            values,
            async (context, note) =>
            {
                var last = await context.InstrumentJobNotes
                    .Where(row => row.InstrumentJobClientId == edit.JobClientId)
                    .MaxAsync(row => (int?)row.Order, cancellationToken)
                    .ConfigureAwait(false);
                context.Add(new CachedInstrumentJobNote
                {
                    ClientId = note.ClientId, InstrumentJobClientId = edit.JobClientId, AnnotationText = note.Text, AnnotationType = note.Type,
                    PendingFileName = note.PendingFileName, Role = role, Order = (last ?? -1) + 1, CreatedAt = ApiDate.Format(source.Clock.GetUtcNow()),
                });
                await source.SendLaterAsync(
                    context,
                    note.PendingFileName is null
                        ? OutboxOperationType.CreateInstrumentJobTextNote
                        : OutboxOperationType.CreateInstrumentJobFileNote,
                    note.ClientId,
                    cancellationToken).ConfigureAwait(false);
            },
            cancellationToken);
}

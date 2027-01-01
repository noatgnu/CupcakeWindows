using Cupcake.Core.Editing;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;

namespace Cupcake.Core.Browsing.Records;

internal sealed class LabGroupInvitationsPage(BrowseSource source) : NotebookPage(source)
{
    private IReadOnlyList<LabGroupInvitationDto>? invitations;

    public override Task RefreshAsync(DetailChoices choices, bool includesNotes, CancellationToken cancellationToken = default) =>
        Source.OnServerAsync(
            async (connection, _, running) => invitations = await connection.GetAsync<IReadOnlyList<LabGroupInvitationDto>>(
                "lab-group-invitations/my_pending_invitations/", running).ConfigureAwait(false),
            cancellationToken);

    private protected override Task<DetailPage?> ReadAsync(
        NotebookContext context, Viewer viewer, DetailChoices choices, CancellationToken cancellationToken) =>
        Task.FromResult<DetailPage?>(new DetailPage(
            "Invitations",
            [
                new DetailSection("Pending Invitations", [.. (invitations ?? []).Select(Entry)])
                {
                    EmptyMessage = invitations is not null ? "Lab group invitations sent to your account's email will appear here."
                        : "Invitations are shown when Cupcake can reach the server.",
                },
            ]));

    private static EntryItem Entry(LabGroupInvitationDto invitation) => new(invitation.LabGroupName, $"Invited by {invitation.InviterName}")
    {
        Text = invitation.Message ?? "",
        Edits =
        [
            new EditOption("Accept", new RecordEdit.AcceptLabGroupInvitation(invitation.Id)) { IsPrimary = true },
            new EditOption("Decline", new RecordEdit.DeclineLabGroupInvitation(invitation.Id, invitation.LabGroupName)) { IsDestructive = true },
        ],
    };
}

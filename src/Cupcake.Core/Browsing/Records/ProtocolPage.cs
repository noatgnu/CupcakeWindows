using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Editing;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Browsing.Records;

internal sealed class ProtocolPage(BrowseSource source, Guid clientId) : NotebookPage(source)
{
    public override Task RefreshAsync(DetailChoices choices, bool includesNotes, CancellationToken cancellationToken = default) =>
        Source.Sync?.Records.ProtocolRatingAsync(clientId, cancellationToken) ?? Task.CompletedTask;

    private protected override async Task<DetailPage?> ReadAsync(
        NotebookContext context, Viewer viewer, DetailChoices choices, CancellationToken cancellationToken)
    {
        if (await context.Protocols.FirstOrDefaultAsync(row => row.ClientId == clientId, cancellationToken).ConfigureAwait(false) is not { } protocol)
        {
            return null;
        }

        var steps = await StepItems.LoadAsync(context, clientId, cancellationToken).ConfigureAwait(false);
        var rating = await context.ProtocolRatings
            .FirstOrDefaultAsync(row => row.ProtocolServerId == protocol.ServerId, cancellationToken)
            .ConfigureAwait(false);
        var sections = new List<DetailSection>();
        var description = HtmlReader.Read(protocol.ProtocolDescription);
        if (!description.IsEmpty)
        {
            sections.Add(new DetailSection("Description", [new TextItem(description)]));
        }

        if (rating is not null)
        {
            sections.Add(new DetailSection(
                "Your Rating",
                [
                    new FieldItem("Complexity", Quantities.Format(rating.ComplexityRating)),
                    new FieldItem("Duration", Quantities.Format(rating.DurationRating)),
                ]));
        }

        if (steps.Sections.Count == 0)
        {
            sections.Add(new DetailSection("Steps", []) { EmptyMessage = "This protocol has no sections." });
        }

        var canEdit = protocol.MissingSince is null && viewer.CanEdit(protocol.OwnerServerId, protocol.EditorServerIds);
        var number = 0;
        sections.AddRange(steps.Sections.Select(section => new DetailSection(
            StepItems.TitleOf(section),
            [.. StepItems.StepsOf(section).Select(step => steps.ItemFor(step, ++number, canEdit))])
        {
            EmptyMessage = "This section has no steps.",
            Edits = !canEdit ? [] :
            [
                new EditOption("Add Step", new RecordEdit.AddStep(section.ClientId)) { IsPrimary = true },
                new EditOption("Rename Section", new RecordEdit.RenameSection(section.ClientId)),
                new EditOption("Delete Section", new RecordEdit.DeleteSection(section.ClientId)) { IsDestructive = true },
            ],
        }));
        return new DetailPage(protocol.ProtocolTitle, [.. sections])
        {
            Edits = protocol.MissingSince is null ? [.. EditsFor(protocol, viewer, canEdit)] : [],
            Badges =
            [
                .. viewer.Role(protocol.OwnerServerId, protocol.EditorServerIds, protocol.ViewerServerIds),
                .. Source.SyncState(protocol.ServerId),
                .. Badge.For(protocol),
            ],
        };
    }

    private IEnumerable<EditOption> EditsFor(CachedProtocol protocol, Viewer viewer, bool canEdit)
    {
        yield return new EditOption("Start Session", new RecordEdit.NewSession(clientId)) { IsPrimary = true };
        if (canEdit)
        {
            yield return new EditOption("Add Section", new RecordEdit.AddSection(clientId));
            yield return new EditOption("Edit Protocol", new RecordEdit.EditProtocol(clientId));
        }

        if (protocol.ServerId is not null && Source.Sync is not null)
        {
            yield return new EditOption("Rate Protocol", new RecordEdit.RateProtocol(clientId));
            if (viewer.Owns(protocol.OwnerServerId) || viewer.IsStaff)
            {
                yield return new EditOption("Manage Access", new RecordEdit.ManageAccess(new RecordLink.Protocol(clientId)));
            }

            yield return new EditOption("Export as Web Page", new RecordEdit.ExportProtocol(clientId));
            yield return new EditOption("Export to protocols.io", new RecordEdit.ExportProtocolToProtocolsIo(clientId));
        }

        if (canEdit)
        {
            yield return new EditOption("Delete Protocol", new RecordEdit.DeleteProtocol(clientId)) { IsDestructive = true };
        }
    }
}

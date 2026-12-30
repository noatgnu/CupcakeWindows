using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Notebooks;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Browsing.Records;

internal sealed class ProtocolPage(BrowseSource source, Guid clientId) : RecordPage(source)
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

        var number = 0;
        sections.AddRange(steps.Sections.Select(section => new DetailSection(
            StepItems.TitleOf(section),
            [.. StepItems.StepsOf(section).Select(step => steps.ItemFor(step, ++number))])
        {
            EmptyMessage = "This section has no steps.",
        }));
        return new DetailPage(protocol.ProtocolTitle, [.. sections])
        {
            Badges =
            [
                .. viewer.Role(protocol.OwnerServerId, protocol.EditorServerIds, protocol.ViewerServerIds),
                .. Source.SyncState(protocol.ServerId),
                .. Badge.For(protocol),
            ],
        };
    }
}

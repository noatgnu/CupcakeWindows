using Cupcake.Core.Notebooks;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Browsing.Records;

internal sealed class ProtocolStepPage(BrowseSource source, Guid stepId) : NotebookPage(source)
{
    private protected override async Task<DetailPage?> ReadAsync(
        NotebookContext context, Viewer viewer, DetailChoices choices, CancellationToken cancellationToken)
    {
        if (await StepItems.ProtocolOfAsync(context, stepId, cancellationToken).ConfigureAwait(false) is not { } protocol)
        {
            return null;
        }

        var steps = await StepItems.LoadAsync(context, protocol.ClientId, cancellationToken).ConfigureAwait(false);
        var (section, step, number) = steps.Find(stepId);
        var canEdit = protocol.MissingSince is null && viewer.CanEdit(protocol.OwnerServerId, protocol.EditorServerIds);
        var item = steps.ItemFor(step, number, canEdit);
        return new DetailPage(
            StepItems.WindowTitle(number, protocol.ProtocolTitle),
            [new DetailSection(StepItems.TitleOf(section), [item with { Edits = [.. item.Edits.Where(option => !option.IsDestructive)], Window = null }])])
        {
            Badges = [.. Badge.For(protocol)],
        };
    }
}

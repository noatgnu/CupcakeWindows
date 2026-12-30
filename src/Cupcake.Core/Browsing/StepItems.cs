using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Browsing;

internal sealed class StepItems
{
    private readonly ILookup<Guid, StepReagentUse> reagents;

    private StepItems(IReadOnlyList<CachedProtocolSection> sections, ILookup<Guid, StepReagentUse> reagents)
    {
        Sections = sections;
        this.reagents = reagents;
    }

    public IReadOnlyList<CachedProtocolSection> Sections { get; }

    public static async Task<StepItems> LoadAsync(NotebookContext context, Guid protocolClientId, CancellationToken cancellationToken)
    {
        var sections = await context.ProtocolSections
            .Include(section => section.Steps)
            .Where(section => section.ProtocolClientId == protocolClientId)
            .OrderBy(section => section.Order)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var uses = await (
            from step in context.ProtocolSteps
            where step.Section!.ProtocolClientId == protocolClientId
            join use in context.StepReagents on step.ClientId equals use.StepClientId
            join reagent in context.Reagents on use.ReagentClientId equals reagent.ClientId
            select new { use, reagent }).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new StepItems(
            sections,
            uses.OrderBy(row => row.use.ServerId ?? long.MaxValue)
                .ToLookup(row => row.use.StepClientId, row => new StepReagentUse(row.use, row.reagent)));
    }

    public static string TitleOf(CachedProtocolSection section)
    {
        var title = HtmlReader.SingleLine(section.SectionDescription);
        var duration = section.SectionDuration is > 0 and var seconds ? $" ({Durations.Compact(seconds)})" : "";
        return (title.Length > 0 ? title : "Untitled Section") + duration;
    }

    public static IEnumerable<CachedProtocolStep> StepsOf(CachedProtocolSection section) => section.Steps.OrderBy(step => step.Order);

    public StepItem ItemFor(CachedProtocolStep step, int number)
    {
        var used = reagents[step.ClientId].ToList();
        return new StepItem(number, StepText.Render(step.StepDescription, used))
        {
            Duration = step.StepDuration is > 0 and var seconds ? Durations.Compact(seconds) : "",
            Reagents = [.. used.Select(Describe)],
        };
    }

    private static string Describe(StepReagentUse reagent)
    {
        var amount = $"{reagent.Reagent.Name}: {Quantities.WithUnit(reagent.Use.Quantity, reagent.Reagent.Unit)}";
        return reagent.Use.Scalable
            ? $"{amount} (×{Quantities.Format(reagent.Use.ScalableFactor)} = {Quantities.WithUnit(reagent.ScaledQuantity, reagent.Reagent.Unit)})"
            : amount;
    }
}

using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Editing;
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

    public static Task<CachedProtocol?> ProtocolOfAsync(NotebookContext context, Guid stepId, CancellationToken cancellationToken) =>
        context.ProtocolSteps
            .Where(step => step.ClientId == stepId)
            .Select(step => step.Section!.Protocol)
            .FirstOrDefaultAsync(cancellationToken);

    public static string WindowTitle(int number, string record) => $"Step {number} - {record}";

    public (CachedProtocolSection Section, CachedProtocolStep Step, int Number) Find(Guid stepId) => Sections
        .SelectMany(section => StepsOf(section).Select(step => (section, step)))
        .Select((row, index) => (row.section, row.step, index + 1))
        .Single(row => row.step.ClientId == stepId);

    public static string TitleOf(CachedProtocolSection section)
    {
        var title = HtmlReader.SingleLine(section.SectionDescription);
        var duration = (section.SectionDuration ?? section.Steps.Sum(step => step.StepDuration)) is > 0 and var seconds ? $" ({Durations.Compact(seconds)})" : "";
        return (title.Length > 0 ? title : "Untitled Section") + duration;
    }

    public static IEnumerable<CachedProtocolStep> StepsOf(CachedProtocolSection section) => section.Steps.OrderBy(step => step.Order);

    public StepItem ItemFor(CachedProtocolStep step, int number, bool canEdit)
    {
        var item = ItemFor(step, number, _ => false, _ => null) with { Window = new RecordLink.ProtocolStep(step.ClientId) };
        return !canEdit ? item : item with
        {
            Reagents =
            [
                .. item.Reagents.Zip(reagents[step.ClientId], (line, use) => line with
                {
                    Edits =
                    [
                        new EditOption("Edit Reagent", new RecordEdit.EditStepReagent(use.Use.ClientId)),
                        new EditOption("Remove Reagent", new RecordEdit.RemoveStepReagent(use.Use.ClientId)) { IsDestructive = true },
                    ],
                }),
            ],
            Edits =
            [
                new EditOption("Edit Step", new RecordEdit.EditStep(step.ClientId)) { IsPrimary = true },
                new EditOption("Attach Reagent", new RecordEdit.AttachReagent(step.ClientId)),
                new EditOption("Delete Step", new RecordEdit.DeleteStep(step.ClientId)) { IsDestructive = true },
            ],
        };
    }

    public StepItem ItemFor(CachedProtocolStep step, int number, Func<Guid, bool> isDone, Func<Guid, EditOption?> mark)
    {
        var used = reagents[step.ClientId].ToList();
        return new StepItem(number, StepText.Render(step.StepDescription, used))
        {
            Duration = step.StepDuration is > 0 and var seconds ? Durations.Compact(seconds) : "",
            Reagents = [.. used.Select(use => new StepLine(Describe(use)) { IsDone = isDone(use.Use.ClientId), Edit = mark(use.Use.ClientId) })],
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

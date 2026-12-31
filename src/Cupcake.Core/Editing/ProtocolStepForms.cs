using System.Globalization;
using Cupcake.Core.Browsing;
using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Editing;

internal sealed class ProtocolStepForms(BrowseSource source)
{
    private const string Name = "name";
    private const string Description = "description";
    private const string Duration = "duration";
    private const string Reagent = "reagent";
    private const string Quantity = "quantity";
    private const string Scalable = "scalable";
    private const string Factor = "factor";
    private const string LostNotes = "Notes and timers that sessions recorded on them are deleted too. This can't be undone.";

    public EditForm AddSection(Guid protocolClientId) => new()
    {
        Title = "Add Section",
        SubmitLabel = "Add",
        Fields = [new TextField(Name, "Section name") { IsRequired = true }],
        Submit = async (values, token) =>
        {
            await source.WriteAsync(
                async context =>
                {
                    var orders = context.ProtocolSections.Where(row => row.ProtocolClientId == protocolClientId).Select(row => (int?)row.Order);
                    var section = new CachedProtocolSection
                    {
                        ProtocolClientId = protocolClientId,
                        SectionDescription = values.Text(Name),
                        Order = (await orders.MaxAsync(token).ConfigureAwait(false) ?? -1) + 1,
                    };
                    context.Add(section);
                    await source.SendLaterAsync(context, OutboxOperationType.CreateSection, section.ClientId, token).ConfigureAwait(false);
                },
                token).ConfigureAwait(false);
            return new EditResult();
        },
    };

    public async Task<EditForm> RenameSectionAsync(Guid clientId, CancellationToken cancellationToken)
    {
        var section = await RequireAsync<CachedProtocolSection>(clientId, cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Rename Section",
            SubmitLabel = "Save",
            Fields = [new TextField(Name, "Section name", HtmlReader.SingleLine(section.SectionDescription)) { IsRequired = true }],
            Submit = async (values, token) =>
            {
                await source.ChangeAsync<CachedProtocolSection>(
                    clientId,
                    row => row.SectionDescription = values.Text(Name),
                    (_, services, running) => services.Protocols.UpdateSectionAsync(
                        clientId,
                        new UpdateProtocolSectionRequest { SectionDescription = values.Text(Name), SectionDuration = section.SectionDuration },
                        running),
                    token).ConfigureAwait(false);
                return new EditResult();
            },
        };
    }

    public async Task<EditForm> DeleteSectionAsync(Guid clientId, CancellationToken cancellationToken)
    {
        var section = await RequireAsync<CachedProtocolSection>(clientId, cancellationToken).ConfigureAwait(false);
        var name = HtmlReader.SingleLine(section.SectionDescription);
        return new EditForm
        {
            Title = "Delete Section?",
            Message = $"\"{(name.Length > 0 ? name : "Untitled Section")}\" and its steps will be deleted. {LostNotes}",
            SubmitLabel = "Delete",
            IsDestructive = true,
            Submit = async (_, token) =>
            {
                await source.RemoveAsync<CachedProtocolSection>(
                    clientId, "sections", context => LocalRemoval.SectionAsync(context, clientId, token), token).ConfigureAwait(false);
                return new EditResult();
            },
        };
    }

    public EditForm AddStep(Guid sectionClientId) => new()
    {
        Title = "New Step",
        SubmitLabel = "Add",
        Fields = StepFields("", null, []),
        Submit = async (values, token) =>
        {
            await source.WriteAsync(
                async context =>
                {
                    var orders = context.ProtocolSteps.Where(row => row.SectionClientId == sectionClientId).Select(row => (int?)row.Order);
                    var step = new CachedProtocolStep
                    {
                        SectionClientId = sectionClientId,
                        StepDescription = values.Html(Description),
                        StepDuration = DurationIn(values),
                        Order = (await orders.MaxAsync(token).ConfigureAwait(false) ?? -1) + 1,
                    };
                    context.Add(step);
                    await source.SendLaterAsync(context, OutboxOperationType.CreateStep, step.ClientId, token).ConfigureAwait(false);
                },
                token).ConfigureAwait(false);
            return new EditResult();
        },
    };

    public async Task<EditForm> EditStepAsync(Guid clientId, CancellationToken cancellationToken)
    {
        var step = await RequireAsync<CachedProtocolStep>(clientId, cancellationToken).ConfigureAwait(false);
        var uses = await source.ReadAsync(
            (context, _) => (
                from use in context.StepReagents
                where use.StepClientId == clientId && use.ServerId != null
                join reagent in context.Reagents on use.ReagentClientId equals reagent.ClientId
                orderby use.ServerId
                select new { use.ServerId, use.Scalable, reagent.Name }).ToListAsync(cancellationToken),
            cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Edit Step",
            Message = StepTextNotice.For(step.StepDescription),
            SubmitLabel = "Save",
            Fields = StepFields(
                step.StepDescription, step.StepDuration, [.. uses.SelectMany(use => Tokens(use.ServerId!.Value, use.Name, use.Scalable))]),
            Submit = async (values, token) =>
            {
                await source.ChangeAsync<CachedProtocolStep>(
                    clientId,
                    row =>
                    {
                        row.StepDescription = values.Html(Description);
                        row.StepDuration = DurationIn(values);
                    },
                    (_, services, running) => services.Protocols.UpdateStepAsync(
                        clientId,
                        new UpdateProtocolStepRequest { StepDescription = values.Html(Description), StepDuration = DurationIn(values) },
                        running),
                    token).ConfigureAwait(false);
                return new EditResult();
            },
        };
    }

    public EditForm DeleteStep(Guid clientId) => new()
    {
        Title = "Delete Step?",
        Message = "Notes and timers that sessions recorded on this step are deleted too. This can't be undone.",
        SubmitLabel = "Delete",
        IsDestructive = true,
        Submit = async (_, token) =>
        {
            await source.RemoveAsync<CachedProtocolStep>(
                clientId, "steps", context => LocalRemoval.StepsAsync(context, [clientId], token), token).ConfigureAwait(false);
            return new EditResult();
        },
    };

    public async Task<EditForm> AttachReagentAsync(Guid stepClientId, CancellationToken cancellationToken)
    {
        var known = await source.ReadAsync(
            (context, _) => ReagentNames.KnownAsync(context, cancellationToken), cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Attach Reagent",
            SubmitLabel = "Attach",
            Fields = [new ReagentField(Reagent, "Reagent", known) { IsRequired = true }, .. AmountFields(null, false, 1)],
            Check = values => values.Reagent(Reagent).Unit.Length == 0 ? "Choose the reagent's unit." : AmountProblem(values),
            Submit = async (values, token) =>
            {
                await source.WriteAsync(
                    async context =>
                    {
                        var use = new CachedStepReagent
                        {
                            StepClientId = stepClientId,
                            ReagentClientId = await ReagentNames.ResolveAsync(context, values.Reagent(Reagent), token).ConfigureAwait(false),
                            Quantity = values.Number(Quantity)!.Value,
                            Scalable = values.IsOn(Scalable),
                            ScalableFactor = FactorIn(values),
                        };
                        context.Add(use);
                        await source.SendLaterAsync(context, OutboxOperationType.CreateStepReagent, use.ClientId, token).ConfigureAwait(false);
                    },
                    token).ConfigureAwait(false);
                return new EditResult();
            },
        };
    }

    public async Task<EditForm> EditReagentAsync(Guid clientId, CancellationToken cancellationToken)
    {
        var (use, reagent) = await UseAsync(clientId, cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Edit Reagent",
            Destination = $"{reagent.Name}, in {reagent.Unit}",
            SubmitLabel = "Save",
            Fields = AmountFields(use.Quantity, use.Scalable, use.ScalableFactor),
            Check = AmountProblem,
            Submit = async (values, token) =>
            {
                var request = new UpdateStepReagentRequest
                {
                    Quantity = values.Number(Quantity)!.Value, Scalable = values.IsOn(Scalable), ScalableFactor = FactorIn(values),
                };
                await source.ChangeAsync<CachedStepReagent>(
                    clientId,
                    row => (row.Quantity, row.Scalable, row.ScalableFactor) = (request.Quantity, request.Scalable, request.ScalableFactor),
                    (_, services, running) => services.Inventory.UpdateStepReagentAsync(clientId, request, running),
                    token).ConfigureAwait(false);
                return new EditResult();
            },
        };
    }

    public async Task<EditForm> RemoveReagentAsync(Guid clientId, CancellationToken cancellationToken)
    {
        var (_, reagent) = await UseAsync(clientId, cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Remove Reagent?",
            Message = $"\"{reagent.Name}\" will be removed from this step. Its stock isn't changed.",
            SubmitLabel = "Remove",
            IsDestructive = true,
            Submit = async (_, token) =>
            {
                await source.RemoveAsync<CachedStepReagent>(
                    clientId,
                    "step-reagents",
                    async context =>
                    {
                        await LocalRemoval.StepReagentAsync(context, clientId, token).ConfigureAwait(false);
                        return [];
                    },
                    token).ConfigureAwait(false);
                return new EditResult();
            },
        };
    }

    private static RowList<FormField> StepFields(string html, int? seconds, RowList<FormOption> tokens) =>
    [
        new RichTextField(Description, "What's this step?", html)
        {
            IsRequired = true,
            Tokens = tokens,
            TokensMessage = "Attach a reagent to this step and sync it to insert its name or amount here.",
        },
        new DurationField(Duration, "Duration (optional)", seconds),
    ];

    private static IEnumerable<FormOption> Tokens(long id, string name, bool isScalable)
    {
        var prefix = string.Create(CultureInfo.InvariantCulture, $"%{id}.");
        yield return new FormOption($"{prefix}name%", $"{name}: name");
        yield return new FormOption($"{prefix}quantity%", $"{name}: quantity");
        if (isScalable)
        {
            yield return new FormOption($"{prefix}scaled_quantity%", $"{name}: scaled quantity");
        }

        yield return new FormOption($"{prefix}unit%", $"{name}: unit");
    }

    private static RowList<FormField> AmountFields(double? quantity, bool isScalable, double factor) =>
    [
        new NumberField(Quantity, "Quantity", quantity) { IsRequired = true },
        new SwitchField(Scalable, "Scalable", isScalable),
        new NumberField(Factor, "Scale factor", factor) { ShownWhen = Scalable },
    ];

    private static string? AmountProblem(FormValues values) =>
        values.Number(Quantity) is not > 0 ? "The quantity has to be more than zero."
        : values.IsOn(Scalable) && values.Number(Factor) is not > 0 ? "The scale factor has to be more than zero."
        : null;

    private static double FactorIn(FormValues values) => values.IsOn(Scalable) ? values.Number(Factor) ?? 1 : 1;

    private static int? DurationIn(FormValues values) => values.Seconds(Duration) is > 0 and var seconds ? seconds : null;

    private Task<(CachedStepReagent Use, CachedReagent Reagent)> UseAsync(Guid clientId, CancellationToken cancellationToken) => source.ReadAsync(
        async (context, _) =>
        {
            var use = await context.RequireAsync<CachedStepReagent>(clientId, cancellationToken).ConfigureAwait(false);
            return (use, await context.RequireAsync<CachedReagent>(use.ReagentClientId, cancellationToken).ConfigureAwait(false));
        },
        cancellationToken);

    private Task<TRow> RequireAsync<TRow>(Guid clientId, CancellationToken cancellationToken)
        where TRow : class, IServerLinked =>
        source.ReadAsync((context, _) => context.RequireAsync<TRow>(clientId, cancellationToken), cancellationToken);
}

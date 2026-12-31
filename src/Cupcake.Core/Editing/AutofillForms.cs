using System.Globalization;
using Cupcake.Core.Browsing;
using Cupcake.Core.Browsing.Records;
using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Metadata;
using Cupcake.Core.Metadata.Sheets;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Sync;

namespace Cupcake.Core.Editing;

internal sealed class AutofillForms(BrowseSource source)
{
    private const string Mode = "mode";
    private const string ByTemplate = "template";
    private const string ByRange = "range";
    private const string ByCombination = "combinations";
    private const string Text = "text";
    private const string Start = "start";
    private const string Increment = "increment";
    private const string Samples = "samples";
    private const string TemplateSamples = "templateSamples";
    private const string Target = "target";
    private const string Strategy = "strategy";
    private const string Variations = "variations";
    private const string Find = "find";
    private const string ReplaceWith = "replace";
    private const string Pools = "pools";
    private const int Shown = 60;
    private const long MostCombinations = 100_000;

    public async Task<EditForm> FillAsync(long columnId, CancellationToken cancellationToken)
    {
        var (column, table, columns) = await source.ReadAsync(
            async (context, viewer) =>
            {
                var (row, owner) = await MetadataTablePage.RequireEditableAsync(context, viewer, columnId, cancellationToken).ConfigureAwait(false);
                return (row, owner, await MetadataTablePage.EditableColumnsAsync(context, viewer, owner, cancellationToken).ConfigureAwait(false));
            },
            cancellationToken).ConfigureAwait(false);
        var count = table.SampleCount;
        var before = ColumnValues.BySample(column, count);
        RowList<string> basic = [ByTemplate, ByRange];
        return new EditForm
        {
            Title = "Autofill",
            Destination = column.Title,
            SubmitLabel = "Apply",
            Fields =
            [
                new ChoiceField(
                    Mode,
                    "Fill with",
                    [
                        new FormOption(ByTemplate, "Template"),
                        new FormOption(ByRange, "Range"),
                        .. source.Sync is not null && columnId > 0
                            ? [new FormOption(ByCombination, "Advanced: combinations in several columns")]
                            : Array.Empty<FormOption>(),
                    ],
                    ByTemplate) { IsRequired = true },
                new TextField(Text, "Template (use {sample_index}, {index} or {n} for the sample number)", "run {sample_index}")
                {
                    ShownWhen = Mode, ShownFor = [ByTemplate],
                },
                new NumberField(Start, "Start value", 1) { ShownWhen = Mode, ShownFor = [ByRange] },
                new NumberField(Increment, "Increment", 1) { ShownWhen = Mode, ShownFor = [ByRange] },
                new TextField(Samples, $"Samples (1 to {count}, for example 1-3, 5)", count > 1 ? $"1-{count}" : "1") { ShownWhen = Mode, ShownFor = basic },
                new TextField(TemplateSamples, "Template samples (for example 1 or 1-2)", "1") { ShownWhen = Mode, ShownFor = [ByCombination] },
                new NumberField(Target, $"Target sample count (at most {count})") { ShownWhen = Mode, ShownFor = [ByCombination] },
                new ChoiceField(
                    Strategy,
                    "Fill strategy",
                    [.. Enum.GetValues<AutofillFillStrategy>().Select(strategy => new FormOption(strategy.ToString(), strategy.DisplayName()))],
                    nameof(AutofillFillStrategy.CartesianProduct)) { ShownWhen = Mode, ShownFor = [ByCombination] },
                new VariationsField(
                    Variations, "Variations", [.. columns.Select(row => new FormOption(Id(row.ServerId), row.Title))])
                {
                    ShownWhen = Mode, ShownFor = [ByCombination],
                },
            ],
            Check = ProblemWith,
            Preview = values => ProblemWith(values) is { } problem ? new FormPreview(problem, [])
                : values.Choice(Mode) == ByCombination
                    ? new FormPreview($"Fills samples 1 to {Id((long)values.Number(Target)!.Value)} in {Count(values.Variations(Variations).Count, "column")}.", [])
                    : PreviewOf(ChangesIn(values)),
            Submit = async (values, token) => values.Choice(Mode) == ByCombination
                ? await CombineAsync(table.ServerId, values, token).ConfigureAwait(false)
                : new EditResult { ToApply = SheetEdit.From("Autofill", ChangesIn(values).Select(change => (columnId, change))) },
        };

        List<SampleChange> ChangesIn(FormValues values)
        {
            var samples = SamplesIn(values, Samples);
            return values.Choice(Mode) == ByTemplate
                ? [.. samples.Select(sample => new SampleChange(sample, before[sample - 1], Filled(values.Html(Text), sample)))]
                : [
                    .. samples.Select((sample, index) => new SampleChange(
                        sample, before[sample - 1], Id((long)values.Number(Start)!.Value + (index * (long)(values.Number(Increment) ?? 1))))),
                ];
        }

        List<int> SamplesIn(FormValues values, string key) => [.. SampleIndexes.Read(values.Text(key), count).Distinct().Order()];

        string? ProblemWith(FormValues values) => values.Choice(Mode) switch
        {
            ByTemplate when values.Html(Text).Length == 0 => "Enter a template.",
            ByRange when !IsWhole(values.Number(Start)) || (values.Number(Increment) is { } step && !IsWhole(step)) =>
                "Start value and increment have to be whole numbers.",
            ByCombination when SamplesIn(values, TemplateSamples).Count == 0 => $"Enter template samples from 1 to {count}.",
            ByCombination when !IsWhole(values.Number(Target)) || values.Number(Target) < 1 || values.Number(Target) > count =>
                $"Target sample count has to be a whole number from 1 to {count}.",
            ByCombination => VariationProblem(values),
            _ => SamplesIn(values, Samples).Count == 0 ? $"Enter sample numbers from 1 to {count}." : null,
        };
    }

    public async Task<EditForm> ReplaceAsync(long columnId, CancellationToken cancellationToken)
    {
        var (column, _) = await source.ReadAsync(
            (context, viewer) => MetadataTablePage.RequireEditableAsync(context, viewer, columnId, cancellationToken), cancellationToken)
            .ConfigureAwait(false);
        return new EditForm
        {
            Title = "Find & Replace",
            Destination = column.Title,
            Message = "Replaces this exact value everywhere it's used in this column, including the default value.",
            SubmitLabel = "Apply",
            Fields =
            [
                new TextField(Find, "Find value") { IsRequired = true },
                new TextField(ReplaceWith, "Replace with") { IsRequired = true },
                new SwitchField(Pools, "Also update sample pools", true),
            ],
            Check = values => values.Html(Find) == values.Html(ReplaceWith) ? "Both values are the same." : null,
            Submit = async (values, token) =>
            {
                ReplaceColumnValueResponse? reply = null;
                await RequireSentAsync([columnId], token).ConfigureAwait(false);
                IReadOnlyList<string> before = [];
                await source.OnServerAsync(
                    async (connection, services, running) =>
                    {
                        await services.Columns.RefreshTableAsync(column.MetadataTableServerId, null, running).ConfigureAwait(false);
                        before = await ValuesOfAsync(columnId, running).ConfigureAwait(false);
                        reply = await connection.PostAsync<ReplaceColumnValueRequest, ReplaceColumnValueResponse>(
                            $"metadata-columns/{columnId}/replace_value/",
                            new ReplaceColumnValueRequest
                            {
                                OldValue = values.Html(Find), NewValue = values.Html(ReplaceWith), UpdatePools = values.IsOn(Pools),
                            },
                            running).ConfigureAwait(false);
                        await services.Columns.RefreshTableAsync(column.MetadataTableServerId, null, running).ConfigureAwait(false);
                    },
                    token).ConfigureAwait(false);
                var after = await ValuesOfAsync(columnId, token).ConfigureAwait(false);
                var changed = before.Zip(after).Count(pair => pair.First == values.Html(Find) && pair.Second == values.Html(ReplaceWith));
                return new EditResult { Refreshes = true, Report = new EditReport("Replace Complete", Describe(changed, reply!)) };
            },
        };
    }

    private static string Describe(int samples, ReplaceColumnValueResponse reply)
    {
        var parts = new[]
        {
            (samples > 0, $"{Count(samples, "sample")} updated"),
            (reply.DefaultValueUpdated, "default value updated"),
            (reply.PoolColumnsUpdated > 0, $"{Count(reply.PoolColumnsUpdated, "pool value")} updated"),
        }.Where(part => part.Item1).Select(part => part.Item2).ToList();
        return parts.Count == 0 ? "No matching values were found." : $"{char.ToUpperInvariant(parts[0][0])}{string.Join(", ", parts)[1..]}.";
    }

    private Task<IReadOnlyList<string>> ValuesOfAsync(long columnId, CancellationToken cancellationToken) => source.ReadAsync(
        async (context, _) =>
        {
            var column = await MetadataForms.RequireColumnAsync(context, columnId, cancellationToken).ConfigureAwait(false);
            var table = await MetadataForms.RequireTableAsync(context, column.MetadataTableServerId, cancellationToken).ConfigureAwait(false);
            return ColumnValues.BySample(column, table.SampleCount);
        },
        cancellationToken);

    private static string? VariationProblem(FormValues values)
    {
        var variations = values.Variations(Variations);
        if (variations.Count == 0)
        {
            return "Add at least one variation.";
        }

        var combinations = 1L;
        foreach (var variation in variations)
        {
            var size = variation.Kind switch
            {
                VariationKind.Range when IsWhole(variation.Start) && IsWhole(variation.End) && IsWhole(variation.Step)
                    && variation.Step >= 1 && variation.End >= variation.Start =>
                    (long)((variation.End!.Value - variation.Start!.Value) / variation.Step!.Value) + 1,
                VariationKind.List => ListOf(variation).Count,
                VariationKind.Pattern when variation.Pattern.Length > 0 && IsWhole(variation.Count) && variation.Count >= 1 => (long)variation.Count.Value,
                _ => 0,
            };
            if (variation.ColumnId.Length == 0)
            {
                return "Choose a column for every variation.";
            }

            if (size == 0)
            {
                return variation.Kind switch
                {
                    VariationKind.Range => "A range needs whole numbers, a step of at least 1, and an end that isn't before its start.",
                    VariationKind.List => "Enter at least one value in every list.",
                    _ => "A pattern needs some text and a count of at least 1.",
                };
            }

            combinations = size > MostCombinations ? long.MaxValue
                : values.Choice(Strategy) == nameof(AutofillFillStrategy.CartesianProduct) ? combinations * size
                : Math.Max(combinations, size);
            if (combinations > MostCombinations)
            {
                return "These variations make too many combinations. Use shorter ranges or lists.";
            }
        }

        return variations.DistinctBy(variation => variation.ColumnId).Count() < variations.Count
            ? "Each column can only have one variation."
            : null;
    }

    private async Task<EditResult> CombineAsync(long tableId, FormValues values, CancellationToken cancellationToken)
    {
        AdvancedAutofillResponse? reply = null;
        var variations = values.Variations(Variations);
        await RequireSentAsync([.. variations.Select(ColumnOf)], cancellationToken).ConfigureAwait(false);
        await source.OnServerAsync(
            async (connection, services, running) =>
            {
                reply = await connection.PostAsync<AdvancedAutofillRequest, AdvancedAutofillResponse>(
                    $"metadata-tables/{tableId}/advanced_autofill/",
                    new AdvancedAutofillRequest
                    {
                        TemplateSamples = [.. SampleIndexes.Read(values.Text(TemplateSamples), int.MaxValue).Take(ushort.MaxValue).Distinct().Order()],
                        TargetSampleCount = (int)values.Number(Target)!.Value,
                        FillStrategy = Enum.Parse<AutofillFillStrategy>(values.Choice(Strategy)!),
                        Variations =
                        [
                            .. variations.Select(variation => variation.Kind switch
                            {
                                VariationKind.Range => AutofillVariationSpec.Range(
                                    ColumnOf(variation), (int)variation.Start!.Value, (int)variation.End!.Value, (int)variation.Step!.Value),
                                VariationKind.List => AutofillVariationSpec.List(ColumnOf(variation), ListOf(variation)),
                                _ => AutofillVariationSpec.ForPattern(ColumnOf(variation), variation.Pattern, (int)variation.Count!.Value),
                            }),
                        ],
                    },
                    running).ConfigureAwait(false);
                await services.Columns.RefreshTableAsync(tableId, null, running).ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(false);
        return new EditResult
        {
            Report = new EditReport(
                "Autofill Complete", $"Modified {Count(reply!.SamplesModified ?? 0, "sample")} across {Count(reply.ColumnsModified ?? 0, "column")}."),
        };
    }

    private async Task RequireSentAsync(IReadOnlyList<long> columnIds, CancellationToken cancellationToken)
    {
        var isWaiting = await source.ReadAsync(
            async (context, _) =>
            {
                foreach (var id in columnIds)
                {
                    if (await context.HasWaitingValuesAsync(id, cancellationToken).ConfigureAwait(false))
                    {
                        return true;
                    }
                }

                return false;
            },
            cancellationToken).ConfigureAwait(false);
        if (isWaiting)
        {
            throw new SyncException("Some of these values are still waiting to sync. Try again after they have been sent.");
        }
    }

    private static FormPreview PreviewOf(List<SampleChange> changes) => new(
        $"{Count(changes.Count, "sample")} will be filled{(changes.Count > Shown ? $". Shows the first {Shown}" : "")}",
        [
            .. changes.Take(Shown).Select(change => new PreviewLine(
                $"Sample {change.Sample}", $"{(change.Before.Length == 0 ? "(empty)" : change.Before)} → {change.After}", "", BadgeTone.Neutral)),
        ]);

    private static string Filled(string template, int sample) =>
        template.Replace("{sample_index}", Id(sample), StringComparison.Ordinal)
            .Replace("{index}", Id(sample), StringComparison.Ordinal)
            .Replace("{n}", Id(sample), StringComparison.Ordinal);

    private static RowList<string> ListOf(AutofillVariation variation) =>
        [.. variation.Values.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];

    private static long ColumnOf(AutofillVariation variation) => long.Parse(variation.ColumnId, CultureInfo.InvariantCulture);

    private static bool IsWhole(double? number) => number is { } value && double.IsInteger(value) && Math.Abs(value) <= int.MaxValue;

    private static string Id(long number) => number.ToString(CultureInfo.InvariantCulture);

    private static string Count(int count, string noun) => count == 1 ? $"1 {noun}" : $"{Id(count)} {noun}s";
}

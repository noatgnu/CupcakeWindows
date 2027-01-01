using System.Globalization;
using Cupcake.Core.Browsing;
using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Metadata;
using Cupcake.Core.Metadata.Sheets;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Reference;

namespace Cupcake.Core.Editing;

internal delegate Task<SheetEdit> ColumnValueSave(IReadOnlyList<int>? samples, string value, CancellationToken cancellationToken);

internal static class ColumnValueForm
{
    private const string Value = "value";
    private const string Years = "years";
    private const string Months = "months";
    private const string Days = "days";
    private const string Samples = "samples";
    private const string Saved = "favourites";
    private const string FromProject = "projectValues";

    public static EditForm Open(
        CachedMetadataColumn column,
        ColumnRules rules,
        int sampleCount,
        bool forSamples,
        int? sample,
        IReadOnlyList<string> known,
        Func<bool, OntologyMatch, TextSearch?> searchFor,
        ColumnValueSave save,
        Favourites? favourites = null,
        Func<CancellationToken, Task<ProjectValues>>? projectValues = null)
    {
        var keys = SdrfSyntax.KeysFor(column.Name, column.Type);
        var isAge = keys is null && SdrfSyntax.IsAge(column.Name, column.Type);
        var chosen = sample is { } number && number >= 1 && number <= sampleCount ? number : (int?)null;
        var current = chosen is { } one ? ColumnValues.BySample(column, sampleCount)[one - 1] : forSamples ? "" : ColumnValues.DefaultOf(column);
        var canStructure = current.Length == 0
            || (keys is not null ? SdrfSyntax.Parse(current, keys).Count > 0 : isAge && SdrfSyntax.ParseAge(current) is not null);
        var fields = keys is not null && canStructure ? KeyFields(keys, current, searchFor(true, OntologyMatch.Contains))
            : isAge && canStructure ? AgeFields(current)
            : [ValueField(rules, current, known, searchFor)];
        var isStructured = canStructure && (keys is not null || isAge);
        return new EditForm
        {
            Title = forSamples && chosen is null ? "Edit Samples" : "Edit Value",
            Destination = column.Title,
            Message = chosen is not null ? $"Only sample {chosen} gets this value."
                : forSamples ? "Only the samples you name get this value."
                : ScopeOf(column, sampleCount),
            SubmitLabel = "Save",
            Fields =
            [
                .. forSamples && chosen is null
                    ? new[] { new TextField(Samples, $"Samples (1 to {sampleCount}, for example 1-3, 5)") { IsRequired = true } }
                    : [],
                .. fields,
                .. favourites is null
                    ? Array.Empty<FormField>()
                    : [new FavouritesField(Saved, "Favourites", column.Name, favourites) { ColumnType = column.Type, ValueOf = ValueOf, Fill = Fill }],
                .. projectValues is null
                    ? Array.Empty<FormField>()
                    : [new ProjectValuesField(FromProject, "Project History") { Load = projectValues, Fill = Fill }],
            ],
            Submit = async (values, token) =>
                new EditResult { Changed = await save(forSamples ? SamplesIn(values) : null, isStructured && isAge ? AgeOf(values) : ValueOf(values), token).ConfigureAwait(false) },
            Check = values => forSamples && SamplesIn(values).Count == 0 ? $"Enter sample numbers from 1 to {sampleCount}."
                : isStructured && isAge && !HasWholeAge(values)
                ? "Enter the age in whole numbers."
                : null,
        };

        string ValueOf(FormValues values) => !isStructured ? values.Text(Value)
            : keys is not null ? SdrfSyntax.Format(keys, key => values.Text(key))
            : !HasWholeAge(values) || new[] { Years, Months, Days }.All(key => values.Number(key) is null) ? ""
            : AgeOf(values);

        RowList<FormOption> Fill(string value)
        {
            if (!isStructured)
            {
                return [new FormOption(Value, value)];
            }

            if (keys is not null)
            {
                var parsed = SdrfSyntax.Parse(value, keys);
                return parsed.Count == 0 ? [] : [.. keys.Select(key => new FormOption(key.Key, parsed.GetValueOrDefault(key.Key) ?? ""))];
            }

            return SdrfSyntax.ParseAge(value) is { } age
                ? [new FormOption(Years, Number(age.Years)), new FormOption(Months, Number(age.Months)), new FormOption(Days, Number(age.Days))]
                : [];
        }

        IReadOnlyList<int> SamplesIn(FormValues values) => chosen is { } only ? [only] : [.. SampleIndexes.Read(values.Text(Samples), sampleCount).Distinct().Order()];
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string AgeOf(FormValues values) =>
        string.Create(CultureInfo.InvariantCulture, $"{Whole(values, Years)}Y{Whole(values, Months)}M{Whole(values, Days)}D");

    private static bool HasWholeAge(FormValues values) => new[] { Years, Months, Days }
        .All(key => values.Number(key) is null or (>= 0 and <= 1000) && double.IsInteger(values.Number(key) ?? 0));

    private static int Whole(FormValues values, string key) => (int)(values.Number(key) ?? 0);

    private static string ScopeOf(CachedMetadataColumn column, int sampleCount)
    {
        var changed = ColumnValues.SamplesWithoutOwnValue(column, sampleCount);
        return column.Modifiers.Count == 0 || changed.Count == sampleCount ? "Applies to every sample."
            : changed.Count == 0 ? "Every sample has its own value, so this only changes the column's default."
            : $"Applies to {ColumnValues.Describe(changed)}. The other samples keep their own values.";
    }

    private static RowList<FormField> AgeFields(string current)
    {
        var age = SdrfSyntax.ParseAge(current);
        return [new NumberField(Years, "Years", age?.Years), new NumberField(Months, "Months", age?.Months), new NumberField(Days, "Days", age?.Days)];
    }

    private static TextField ValueField(ColumnRules rules, string current, IEnumerable<string> known, Func<bool, OntologyMatch, TextSearch?> searchFor) =>
        new(Value, "Value", current)
        {
            Suggestions = [.. rules.AllowedValues.Concat(known).Append(ColumnValues.NotApplicable).Append(ColumnValues.NotAvailable).Distinct()],
            Search = searchFor(false, OntologyMatch.Contains), StartSearch = searchFor(false, OntologyMatch.StartsWith),
            Warning = rules.ProblemWith,
        };

    private static RowList<FormField> KeyFields(RowList<SdrfKey> keys, string current, TextSearch? search)
    {
        var parsed = SdrfSyntax.Parse(current, keys);
        return
        [
            .. keys.Select(key => new TextField(key.Key, key.Label, parsed.GetValueOrDefault(key.Key) ?? "")
            {
                Suggestions = key.Options,
                Search = key.Key == SdrfSyntax.Name && keys == SdrfSyntax.Modification ? search : null,
            }),
        ];
    }
}

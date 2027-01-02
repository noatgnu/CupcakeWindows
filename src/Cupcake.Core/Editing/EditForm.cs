using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Browsing;
using Cupcake.Core.Networking.Metadata;
using Cupcake.Core.Notebooks.Entities;

namespace Cupcake.Core.Editing;

public sealed record FormOption(string Id, string Label)
{
    public string Detail { get; init; } = "";

    public override string ToString() => Label;
}

public abstract record FormField(string Key, string Label)
{
    public bool IsRequired { get; init; }

    public string ShownWhen { get; init; } = "";

    public RowList<string> ShownFor { get; init; } = [];

    internal abstract object? InitialValue { get; }

    internal virtual bool IsMissing(object? value) => value is null;
}

public sealed record SuggestedText(string Value, string Label, string Detail)
{
    public RowList<FormOption> Fills { get; init; } = [];

    public override string ToString() => Value;
}

public delegate Task<IReadOnlyList<SuggestedText>> TextSearch(string search, CancellationToken cancellationToken);

public sealed record TextField(string Key, string Label, string Value = "") : FormField(Key, Label)
{
    public bool IsMultiline { get; init; }

    public bool IsSecret { get; init; }

    public RowList<string> Suggestions { get; init; } = [];

    public TextSearch? Search { get; init; }

    public TextSearch? StartSearch { get; init; }

    public Func<FormValues, string, CancellationToken, Task<IReadOnlyList<SuggestedText>>>? SearchWith { get; init; }

    public Func<string, string?>? Warning { get; init; }

    internal override object InitialValue => Value;

    internal override bool IsMissing(object? value) => string.IsNullOrWhiteSpace(value as string);
}

public sealed record RichTextField(string Key, string Label, string Html = "") : FormField(Key, Label)
{
    public RowList<FormOption> Tokens { get; init; } = [];

    public string TokensMessage { get; init; } = "";

    internal override object InitialValue => Html;

    internal override bool IsMissing(object? value) => HtmlReader.Read(value as string).IsEmpty;
}

public sealed record NumberField(string Key, string Label, double? Value = null) : FormField(Key, Label)
{
    public int? Least { get; init; }

    public int? Most { get; init; }

    internal override object? InitialValue => Value;
}

public sealed record SliderField(string Key, string Label, int Minimum, int Maximum, int Value) : FormField(Key, Label)
{
    internal override object InitialValue => (double)Value;
}

public sealed record DayField(string Key, string Label, DateOnly? Value) : FormField(Key, Label)
{
    internal override object? InitialValue => Value;
}

public sealed record PhotoField(string Key, string Label) : FormField(Key, Label)
{
    internal override object? InitialValue => null;
}

public sealed record ShareLabel(string Kind, string Title, string Subtitle, string Footer, RowList<FormOption> Links);

public sealed record ShareField(string Key, string Label, ShareLabel Share) : FormField(Key, Label)
{
    internal override object? InitialValue => null;
}

public sealed record ColumnMappingField(string Key, string Label, ColumnOverrideMapping Mapping) : FormField(Key, Label)
{
    internal override object InitialValue => Mapping;
}

public sealed record FavouritesField(string Key, string Label, string ColumnName, Favourites Favourites) : FormField(Key, Label)
{
    public required Func<FormValues, string> ValueOf { get; init; }

    public required Func<string, RowList<FormOption>> Fill { get; init; }

    public required string ColumnType { get; init; }

    internal override object? InitialValue => null;

    public Task AddAsync(FavouriteScope scope, long? labGroup, string value, string displayName, CancellationToken cancellationToken = default) =>
        Favourites.AddAsync(
            scope,
            labGroup,
            new CachedFavouriteMetadataOption
            {
                Name = ColumnName, Type = ColumnType, Value = value, DisplayValue = displayName.Trim() is { Length: > 0 } shown ? shown : null,
            },
            cancellationToken);
}

public sealed record ProjectValues(RowList<string> SessionNotes, RowList<string> History);

public sealed record ProjectValuesField(string Key, string Label) : FormField(Key, Label)
{
    public required Func<CancellationToken, Task<ProjectValues>> Load { get; init; }

    public required Func<string, RowList<FormOption>> Fill { get; init; }

    internal override object? InitialValue => null;
}

public sealed record LinkField(string Key, string Label, RecordLink Link) : FormField(Key, Label)
{
    internal override object? InitialValue => null;
}

public sealed record TableLinkField(string Key, string Label, string? Link) : FormField(Key, Label)
{
    public required Func<CancellationToken, Task<string>> Generate { get; init; }

    public required Func<CancellationToken, Task> Revoke { get; init; }

    internal override object? InitialValue => null;
}

public sealed record ReagentName(string Name, string Unit)
{
    public static RowList<string> Units { get; } =
        ["nL", "uL", "mL", "L", "ng", "ug", "mg", "g", "kg", "nM", "uM", "mM", "M", "ea", "pieces", "other"];

    public override string ToString() => $"{Name} ({Unit})";
}

public sealed record ReagentField(string Key, string Label, RowList<ReagentName> Known) : FormField(Key, Label)
{
    internal override object InitialValue => new ReagentName("", "");

    internal override bool IsMissing(object? value) => value is not ReagentName { Name.Length: > 0 };
}

public sealed record SwitchField(string Key, string Label, bool Value) : FormField(Key, Label)
{
    internal override object InitialValue => Value;
}

public sealed record DurationField(string Key, string Label, int? Seconds = null) : FormField(Key, Label)
{
    internal override object? InitialValue => Seconds;
}

public sealed record MomentField(string Key, string Label, DateTimeOffset Value) : FormField(Key, Label)
{
    internal override object InitialValue => Value;
}

public sealed record ChoiceField(string Key, string Label, RowList<FormOption> Options, string? Selected = null) : FormField(Key, Label)
{
    public string EmptyMessage { get; init; } = "";

    internal override object? InitialValue => Selected;
}

public sealed record ChecklistField(string Key, string Label, RowList<FormOption> Options, RowList<string> Selected) : FormField(Key, Label)
{
    public string EmptyMessage { get; init; } = "";

    internal override object InitialValue => Selected;

    internal override bool IsMissing(object? value) => value is not RowList<string> { Count: > 0 };
}

public delegate Task<IReadOnlyList<FormOption>> PeopleSearch(string search, CancellationToken cancellationToken);

public sealed record PeopleField(string Key, string Label, RowList<FormOption> People) : FormField(Key, Label)
{
    public required PeopleSearch Search { get; init; }

    internal override object InitialValue => new RowList<string>([.. People.Select(person => person.Id)]);
}

public sealed record FileField(string Key, string Label, RowList<string> Extensions) : FormField(Key, Label)
{
    public const string AnyExtension = "*";

    internal override object? InitialValue => null;
}

public sealed record SketchField(string Key, string Label) : FormField(Key, Label)
{
    internal override object? InitialValue => null;
}

public sealed record CalculatorField(string Key, string Label, bool IsMolarity) : FormField(Key, Label)
{
    public RowList<ReagentWeight> Reagents { get; init; } = [];

    internal override object? InitialValue => null;
}

public sealed record ReagentWeight(string Name, double MolecularWeight);

public enum VariationKind
{
    Range,
    List,
    Pattern,
}

public sealed record AutofillVariation(string ColumnId = "", VariationKind Kind = VariationKind.Range)
{
    public double? Start { get; init; } = 1;

    public double? End { get; init; } = 10;

    public double? Step { get; init; } = 1;

    public string Values { get; init; } = "";

    public string Pattern { get; init; } = "{i}";

    public double? Count { get; init; } = 10;
}

public sealed record VariationsField(string Key, string Label, RowList<FormOption> Columns) : FormField(Key, Label)
{
    internal override object InitialValue => new RowList<AutofillVariation>([]);
}

public sealed record PreviewLine(string Title, string Detail, string Note, BadgeTone Tone)
{
    public bool IsHeading { get; init; }
}

public sealed record FormPreview(string Summary, RowList<PreviewLine> Lines)
{
    public string SubmitLabel { get; init; } = "";

    public bool CanSubmit { get; init; } = true;

    public string OtherLabel { get; init; } = "";
}

public sealed class ConfirmationNeededException(string message, string label, string topic) : Exception(message)
{
    public string Label { get; } = label;

    public string Topic { get; } = topic;
}

public sealed class FormValues
{
    private readonly Dictionary<string, object?> values;

    internal FormValues(IEnumerable<FormField> fields)
    {
        values = fields.ToDictionary(field => field.Key, field => field.InitialValue);
    }

    public object? this[string key]
    {
        get => values[key];
        set => values[key] = values.ContainsKey(key) ? value : throw new ArgumentException($"There is no field {key}.", nameof(key));
    }

    public string ConfirmedTopic { get; set; } = "";

    public bool ChoseOther { get; set; }

    public string Text(string key) => ((string?)values[key] ?? "").Trim();

    public bool IsOn(string key) => values[key] is true;

    public double? Number(string key) => values[key] as double?;

    public DateOnly? Day(string key) => values[key] as DateOnly?;

    public string? Choice(string key) => values[key] as string;

    public bool Has(string key) => values.ContainsKey(key);

    public string Html(string key) => (string?)values[key] ?? "";

    public ReagentName Reagent(string key) => (ReagentName)values[key]!;

    public int Seconds(string key) => values[key] as int? ?? 0;

    public DateTimeOffset Moment(string key) => (DateTimeOffset)values[key]!;

    public RowList<AutofillVariation> Variations(string key) => values[key] as RowList<AutofillVariation> ?? [];

    public bool IsShown(FormField field) =>
        field.ShownWhen.Length == 0 || (field.ShownFor.Count == 0 ? IsOn(field.ShownWhen) : field.ShownFor.Contains(Choice(field.ShownWhen) ?? ""));

    public ColumnOverrideMapping Mapping(string key) => (ColumnOverrideMapping)values[key]!;

    public RowList<string> Chosen(string key) => values[key] as RowList<string> ?? [];
}

public sealed class EditForm
{
    public required string Title { get; init; }

    public required string SubmitLabel { get; init; }

    public string DismissLabel { get; init; } = "Cancel";

    public string Message { get; init; } = "";

    public string Destination { get; init; } = "";

    public bool IsDestructive { get; init; }

    public bool RunsAtOnce { get; init; }

    public bool CanLeave { get; init; }

    public bool ShowsPreviewFirst { get; init; }

    public RowList<FormField> Fields { get; init; } = [];

    public Func<FormValues, FormPreview>? Preview { get; init; }

    public Func<FormValues, CancellationToken, Task>? Prepare { get; init; }

    internal Func<FormValues, string?> Check { get; init; } = _ => null;

    internal Func<FormValues, CancellationToken, Task<EditResult>> Submit { get; init; } = (_, _) => Task.FromResult(new EditResult());

    public FormValues CreateValues() => new(Fields);

    public string? ProblemWith(FormValues values) =>
        Fields.FirstOrDefault(field => field.IsRequired && field.IsMissing(values[field.Key])) is { } missing
            ? $"{missing.Label} is needed."
            : Check(values);

    public Task<EditResult> SubmitAsync(FormValues values, CancellationToken cancellationToken = default) =>
        ProblemWith(values) is { } problem
            ? throw new InvalidOperationException(problem)
            : Submit(values, cancellationToken);
}

using Cupcake.Core.Browsing;
using Cupcake.Core.Metadata;
using Cupcake.Core.Metadata.Sheets;

namespace Cupcake.Core.Editing;

internal static class SheetForms
{
    private const string Template = "template";
    private const string Start = "start";
    private const string Step = "step";
    private const string Width = "width";
    private const string Pasted = "pasted";
    private const string Scope = "scope";
    private const string OneColumn = "column";
    private const string WholeTable = "table";
    private const string Find = "find";
    private const string ReplaceWith = "replace";
    private const string MatchCase = "matchCase";
    private const string MatchCell = "matchCell";
    private const int SeriesShown = 4;
    private const int PastedShown = 120;
    private const int MatchesShown = 60;
    private const int WidestNumber = 8;

    public static EditForm Fill(SheetTable table, SheetRange range)
    {
        var area = range.Within(table);
        var known = SampleSeries.From(table.Columns[area.FirstColumn].ValueAt(area.FirstSample));
        return new EditForm
        {
            Title = "Fill Series",
            Destination = table.Describe(area),
            SubmitLabel = "Apply",
            Fields =
            [
                new TextField(Template, "Template (use {n} for the number)", known.Template),
                new NumberField(Start, "Start", known.Start),
                new NumberField(Step, "Step", known.Step),
                new NumberField(Width, "Digits (0 for no leading zeros)", known.Width),
            ],
            Check = SeriesProblem,
            Preview = values => new FormPreview(
                SeriesProblem(values) ?? string.Join(", ", Enumerable.Range(0, SeriesShown).Select(SeriesOf(values).ValueAt)), []),
            Submit = (values, _) => Task.FromResult(new EditResult { ToApply = SheetEdit.FillSeries(table, area, SeriesOf(values)) }),
        };
    }

    public static EditForm Paste(RecordEdit.PasteCells paste, OfflineTerms terms)
    {
        var verdicts = new TermVerdicts();
        return new EditForm
        {
            Title = "Paste",
            Destination = $"From {paste.Table.Describe(new SheetRange(paste.Start))}",
            Message = "Paste rows copied from Excel or another table here, then check the changes below.",
            SubmitLabel = "Paste All",
            Fields = [new TextField(Pasted, "Copied cells", paste.Text) { IsMultiline = true }],
            Check = values => CellsOf(values).EditableCount == 0 ? "There is nothing to paste here." : null,
            Prepare = CheckTermsAsync,
            Preview = values => PreviewOf(CellsOf(values)),
            Submit = async (values, token) =>
            {
                await CheckTermsAsync(values, token).ConfigureAwait(false);
                return new EditResult { ToApply = CellsOf(values).ToEdit(includesFlagged: !values.ChoseOther) };
            },
        };

        PastedCells CellsOf(FormValues values) =>
            PastedCells.Read(values.Html(Pasted), paste.Table, paste.Start, (rules, value) => rules.ProblemWith(value, verdicts));

        Task CheckTermsAsync(FormValues values, CancellationToken cancellationToken)
        {
            var rules = paste.Table.Columns.ToDictionary(column => column.Id, column => column.Rules);
            return terms.CheckAsync(
                verdicts,
                CellsOf(values).Cells
                    .Where(cell => !cell.IsLocked)
                    .Select(cell => (Rules: rules[cell.ColumnId], cell.Change.After))
                    .Where(entry => entry.Rules is not null)
                    .Select(entry => (entry.Rules!, entry.After))
                    .Distinct(),
                cancellationToken);
        }
    }

    public static EditForm Replace(RecordEdit.ReplaceInCells replace)
    {
        var column = replace.Table.Columns.FirstOrDefault(column => column.Id == replace.ColumnServerId) ?? replace.Table.Columns[0];
        return new EditForm
        {
            Title = "Find & Replace",
            SubmitLabel = "Replace All",
            Fields =
            [
                new ChoiceField(
                    Scope, "Look in", [new FormOption(OneColumn, column.Title), new FormOption(WholeTable, "The whole table")],
                    replace.InWholeTable ? WholeTable : OneColumn) { IsRequired = true },
                new TextField(Find, "Find"),
                new TextField(ReplaceWith, "Replace with"),
                new SwitchField(MatchCase, "Match case", false),
                new SwitchField(MatchCell, "Match whole cell", false),
            ],
            Check = values => MatchesOf(values).Matches.Count == 0 ? "Nothing matches." : null,
            Preview = values =>
            {
                var (matches, locked) = MatchesOf(values);
                return new FormPreview(
                    string.Join('\n', new[]
                    {
                        $"Will replace {Count(matches.Count, "cell")} in {Count(matches.Select(match => match.ColumnId).Distinct().Count(), "column")}",
                        locked > 0 ? $"Skips {Count(locked, "locked cell")}" : "",
                        matches.Count > MatchesShown ? $"Shows the first {MatchesShown}" : "",
                    }.Where(text => text.Length > 0)),
                    [.. matches.Take(MatchesShown).Select(LineFor)]) { CanSubmit = matches.Count > 0 };
            },
            Submit = (values, _) => Task.FromResult(new EditResult
            {
                ToApply = SheetEdit.From("Find & Replace", MatchesOf(values).Matches.Select(match => (match.ColumnId, match.Change))),
            }),
        };

        (RowList<PastedCell> Matches, int LockedCount) MatchesOf(FormValues values) =>
            new TextReplacement(values.Html(Find), values.Html(ReplaceWith), values.IsOn(MatchCase), values.IsOn(MatchCell))
                .In(replace.Table, values.Choice(Scope) == WholeTable ? null : column.Id);
    }

    private static FormPreview PreviewOf(PastedCells cells) => new(
        string.Join('\n', new[]
        {
            $"{Count(cells.EditableCount, "cell")} will change",
            cells.FlaggedCount > 0 ? $"{Count(cells.FlaggedCount, "value")} to check" : "",
            cells.LockedCount > 0 ? $"Skips {Count(cells.LockedCount, "locked cell")}" : "",
            cells.IgnoredRows + cells.IgnoredColumns > 0
                ? $"Leaves out {Count(cells.IgnoredRows, "row")} and {Count(cells.IgnoredColumns, "column")} past the end of the table"
                : "",
            cells.Cells.Count > PastedShown ? $"Shows the first {PastedShown} of {cells.Cells.Count} cells" : "",
        }.Where(text => text.Length > 0)),
        [.. cells.Cells.Take(PastedShown).Select(LineFor)])
    {
        SubmitLabel = $"Paste All ({cells.EditableCount})",
        CanSubmit = cells.EditableCount > 0,
        OtherLabel = cells is { FlaggedCount: > 0, ValidCount: > 0 } ? $"Paste Valid Only ({cells.ValidCount})" : "",
    };

    private static PreviewLine LineFor(PastedCell cell) => new(
        $"{cell.ColumnTitle} · Sample {cell.Change.Sample}",
        $"{Shown(cell.Change.Before)} → {Shown(cell.Change.After)}",
        cell.IsLocked ? "Locked, so it's skipped" : cell.Problem ?? "",
        cell.Problem is null ? BadgeTone.Neutral : BadgeTone.Critical);

    private static string Shown(string value) => value.Length == 0 ? "(empty)" : value;

    private static string Count(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";

    private static SampleSeries SeriesOf(FormValues values) =>
        new(values.Html(Template), (long)values.Number(Start)!.Value, (long)values.Number(Step)!.Value, (int)values.Number(Width)!.Value);

    private static string? SeriesProblem(FormValues values) =>
        !IsWhole(values.Number(Start), -int.MaxValue, int.MaxValue) || !IsWhole(values.Number(Step), -int.MaxValue, int.MaxValue) ? "Start and step have to be whole numbers."
        : !IsWhole(values.Number(Width), 0, WidestNumber) ? $"Digits has to be a whole number from 0 to {WidestNumber}."
        : null;

    private static bool IsWhole(double? number, int least, int most) =>
        number is { } value && double.IsInteger(value) && value >= least && value <= most;
}

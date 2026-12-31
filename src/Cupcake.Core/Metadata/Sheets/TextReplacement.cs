using Cupcake.Core.Browsing;

namespace Cupcake.Core.Metadata.Sheets;

public sealed record TextReplacement(string Find, string ReplaceWith, bool MatchesCase, bool MatchesWholeCell)
{
    public (RowList<PastedCell> Matches, int LockedCount) In(SheetTable table, long? columnId)
    {
        if (Find.Length == 0)
        {
            return ([], 0);
        }

        var changes = (from column in table.Columns
                       where columnId is null || column.Id == columnId
                       from sample in Enumerable.Range(1, table.Samples.Count)
                       let before = column.ValueAt(sample)
                       let after = Replace(before)
                       where after != before
                       select new PastedCell(column.Id, column.Title, new SampleChange(sample, before, after), !column.CanEdit, null)).ToList();
        return ([.. changes.Where(change => !change.IsLocked)], changes.Count(change => change.IsLocked));
    }

    private string Replace(string value)
    {
        var comparison = MatchesCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        return !MatchesWholeCell ? value.Replace(Find, ReplaceWith, comparison) : value.Equals(Find, comparison) ? ReplaceWith : value;
    }
}

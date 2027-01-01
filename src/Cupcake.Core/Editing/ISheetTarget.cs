using Cupcake.Core.Metadata.Sheets;

namespace Cupcake.Core.Editing;

public sealed record SheetSaved(
    IReadOnlyList<ColumnChange> Saved, IReadOnlyList<ColumnChange> Failed, int Kept, IReadOnlyList<string> Problems, bool IsQueued);

public interface ISheetTarget
{
    Task<SheetSaved> SaveAsync(SheetEdit edit, bool keepsNewerValues, CancellationToken cancellationToken);
}

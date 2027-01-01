using Cupcake.Core.Editing;
using Cupcake.Core.Networking.Dtos;

namespace Cupcake.Core.Browsing.Records;

internal static class ColumnTemplateRows
{
    public static string VisibilityOf(string visibility) => visibility switch
    {
        "private" => "Private",
        "group" => "Lab Group",
        "public" => "Public",
        "global" => "Global",
        _ => visibility,
    };

    public static EntryItem Entry(MetadataColumnTemplateDto template) => new(
        template.Name,
        string.Join(" · ", new[] { template.ColumnName, VisibilityOf(template.Visibility), template.SchemaName }.Where(text => !string.IsNullOrEmpty(text))))
    {
        Edits =
        [
            .. template.CanEdit ? [new EditOption("Edit", new RecordEdit.EditColumnTemplate(template.Id)) { IsPrimary = true }] : Array.Empty<EditOption>(),
            new EditOption("Duplicate", new RecordEdit.DuplicateColumnTemplate(template.Id)),
            .. template.CanEdit ? [new EditOption("Share", new RecordEdit.OpenColumnTemplateShares(template.Id, template.Name))] : Array.Empty<EditOption>(),
            .. template.CanDelete
                ? [new EditOption("Delete", new RecordEdit.DeleteColumnTemplate(template.Id, template.Name)) { IsDestructive = true }]
                : Array.Empty<EditOption>(),
        ],
    };
}

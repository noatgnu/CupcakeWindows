using Cupcake.Core.Editing;
using Cupcake.Core.Metadata.Documents;
using Cupcake.Core.Metadata.Sheets;
using Cupcake.Core.Metadata;
using Cupcake.Core.Reference;
using Cupcake.Core.Storage;
using System.Globalization;

namespace Cupcake.Core.Browsing.Records;

internal sealed class SdrfDocumentPage(SdrfDocuments documents, Guid documentId, ViewPreferences preferences, OfflineTerms terms) : RecordPage
{
    private const int Grouped = 1;

    public override SdrfDocuments Documents => documents;

    public static SheetTable TableOf(SdrfDocument document) => TableOf(document, [.. ViewsOf(document, null)], "");

    public override ReferenceStore? Reference => terms.Store;

    public override Task<DetailPage?> LoadAsync(DetailChoices choices, CancellationToken cancellationToken = default) => Task.Run(
        async () =>
        {
            if (documents.Find(documentId) is not { } document)
            {
                return null;
            }

            var verdicts = new TermVerdicts();
            await terms.CheckAsync(
                verdicts,
                document.Columns.Select(column => column.AsMetadataColumn()).SelectMany(column => ColumnView.ValuesOf(column, ColumnRules.Of(column))),
                cancellationToken).ConfigureAwait(false);
            return Show(document, choices, verdicts);
        },
        cancellationToken);

    public override void Remember(DetailChoices choices)
    {
        if (choices.TryGetValue(MetadataTablePage.Layout, out var layout))
        {
            preferences.GroupsMetadataByColumn = layout == Grouped;
        }
    }

    private static IEnumerable<ColumnView> ViewsOf(SdrfDocument document, TermVerdicts? verdicts) => document.Columns.Select((column, index) =>
        new ColumnView(column.AsMetadataColumn(index), document.SampleCount, [], ColumnRules.Of(column.AsMetadataColumn(index)), verdicts)
        {
            CanEditValue = true,
            Settings =
            [
                .. document.SampleCount > 0
                    ? [new EditOption("Find & Replace", new RecordEdit.ReplaceInSdrfColumn(column.Id))]
                    : Array.Empty<EditOption>(),
                new EditOption("Remove Column", new RecordEdit.RemoveSdrfColumn(column.Id)) { IsDestructive = true },
            ],
        });

    private static SheetTable TableOf(SdrfDocument document, IReadOnlyList<ColumnView> views, string emptyMessage) => new(
        0,
        [.. views.Select(view => view.Sheet)],
        ColumnView.LabelsOf(document.Columns.Select(column => column.AsMetadataColumn()), document.SampleCount),
        CanEdit: true)
    {
        EmptyMessage = emptyMessage,
    };

    private DetailPage? Show(SdrfDocument document, DetailChoices choices, TermVerdicts verdicts)
    {
        var isGrouped = choices.TryGetValue(MetadataTablePage.Layout, out var layout) ? layout == Grouped : preferences.GroupsMetadataByColumn;
        var onlyAttention = choices.IsOn(MetadataTablePage.NeedsAttention);
        var all = ViewsOf(document, verdicts).ToList();
        var attention = all.Count(view => view.NeedsAttention);
        var views = all
            .Where(view => view.Column.Title.Contains(choices.Search.Trim(), StringComparison.CurrentCultureIgnoreCase))
            .Where(view => !onlyAttention || view.NeedsAttention)
            .ToList();
        var emptyMessage = all.Count == 0 ? "No columns."
            : views.Count > 0 ? document.SampleCount == 0 ? "This document has no samples." : ""
            : onlyAttention ? "No columns need attention."
            : "No columns match.";
        return new DetailPage(
            document.Name,
            [new DetailSection($"Columns ({views.Count})", [.. views.Select(view => view.Entry)]) { EmptyMessage = emptyMessage }])
        {
            Badges =
            [
                .. StatusOf(document.Attachment),
                .. document.TemplateName is { } template ? [new Badge(template)] : Array.Empty<Badge>(),
                .. attention > 0
                    ? [new Badge(string.Create(CultureInfo.InvariantCulture, $"Needs attention ({attention})"), BadgeTone.Caution)]
                    : Array.Empty<Badge>(),
                .. document is { IsExternalFileBehind: true, ExternalFile: { } file }
                    ? [new Badge($"Changes aren't in {Path.GetFileName(file)}. Export to save them there.", BadgeTone.Critical)]
                    : Array.Empty<Badge>(),
            ],
            Edits =
            [
                new EditOption("Add Column", new RecordEdit.AddSdrfColumn()) { IsPrimary = true },
                new EditOption("Attach to Job", new RecordEdit.AttachSdrf()) { IsPrimary = true },
                new EditOption("Export TSV", new RecordEdit.ExportSdrf()) { IsPrimary = true },
            ],
            Choices =
            [
                new DetailChoice(MetadataTablePage.Layout, "Layout", ["Grid", "Grouped"], isGrouped ? Grouped : 0),
                new DetailChoice(MetadataTablePage.NeedsAttention, "Only columns that need attention", [], onlyAttention ? 1 : 0),
            ],
            ShowsGrid = !isGrouped,
            Sheet = TableOf(document, views, emptyMessage),
        };
    }

    private static Badge[] StatusOf(SdrfAttachment? attachment) => attachment switch
    {
        SdrfAttachment.Waiting waiting => [new Badge($"Waiting to attach to {waiting.JobName}", BadgeTone.Caution)],
        SdrfAttachment.Attached attached => [new Badge($"Attached to {attached.JobName}", BadgeTone.Good)],
        _ => [],
    };
}

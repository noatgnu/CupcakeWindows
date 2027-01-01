using System.Globalization;
using Cupcake.Core.Editing;
using Cupcake.Core.Metadata.Documents;

namespace Cupcake.Core.Browsing.Records;

internal sealed class SdrfLibraryPage(SdrfDocuments documents) : RecordPage
{
    public override SdrfDocuments Documents => documents;

    public override Task<DetailPage?> LoadAsync(DetailChoices choices, CancellationToken cancellationToken = default) => Task.Run(
        DetailPage? () => new DetailPage(
            "SDRF Metadata Editor",
            [
                new DetailSection("Local SDRF Files", [.. documents.All.Select(Entry)])
                {
                    EmptyMessage = "No Local SDRF Files Yet\nCreate a table from a bundled sdrf-pipelines template or open an existing .sdrf.tsv file offline without signing in.",
                    Edits = SdrfLibrary.Edits,
                },
            ]),
        cancellationToken);

    private static EntryItem Entry(SdrfDocument document) => new(
        document.Name,
        string.Create(
            CultureInfo.InvariantCulture,
            $"Samples: {document.SampleCount} · Columns: {document.Columns.Count}{(document.TemplateName is { } template ? $" · {template}" : "")}"))
    {
        Badges =
        [
            document.Attachment switch
            {
                SdrfAttachment.Waiting => new Badge("Waiting to attach", BadgeTone.Caution),
                SdrfAttachment.Attached attached => new Badge($"Attached to {attached.JobName}", BadgeTone.Good),
                _ => new Badge("Local SDRF"),
            },
        ],
        Edits =
        [
            new EditOption("Open", new RecordEdit.OpenSdrfDocument(document.Id)) { IsPrimary = true },
            new EditOption("Delete", new RecordEdit.DeleteSdrfDocument(document.Id)) { IsDestructive = true },
        ],
    };
}

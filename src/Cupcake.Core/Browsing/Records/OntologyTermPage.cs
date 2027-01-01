using Cupcake.Core.Metadata;
using Cupcake.Core.Reference;

namespace Cupcake.Core.Browsing.Records;

internal sealed class OntologyTermPage(OntologyTerm term) : RecordPage
{
    public override Task<DetailPage?> LoadAsync(DetailChoices choices, CancellationToken cancellationToken = default) =>
        Task.FromResult<DetailPage?>(new DetailPage(term.Title, [.. OntologyTermText.Describe(term)]));
}

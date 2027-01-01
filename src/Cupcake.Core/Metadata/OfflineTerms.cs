using Cupcake.Core.Editing;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Reference;
using Cupcake.Core.Sync;

namespace Cupcake.Core.Metadata;

internal sealed class OfflineTerms(ReferenceStore? store)
{
    private const int ShownForColumn = 10;
    private const int ShownForSource = 8;
    private const int ShownForDocument = 12;

    public ReferenceStore? Store => store;

    public async Task<IReadOnlyDictionary<string, OfflineColumnTemplate>> TemplatesAsync(IEnumerable<string> columns, CancellationToken cancellationToken)
    {
        try
        {
            return store is null
                ? new Dictionary<string, OfflineColumnTemplate>()
                : await store.TemplatesForAsync([.. columns.Distinct(StringComparer.OrdinalIgnoreCase)], cancellationToken).ConfigureAwait(false);
        }
        catch (SyncException)
        {
            return new Dictionary<string, OfflineColumnTemplate>();
        }
    }

    public Task<IReadOnlyList<OfflineColumnTemplate>> SearchTemplatesAsync(string text, CancellationToken cancellationToken) =>
        store?.SearchTemplatesAsync(text, cancellationToken) ?? Task.FromResult<IReadOnlyList<OfflineColumnTemplate>>([]);

    public async Task<IReadOnlyList<SuggestedText>> SuggestAsync(
        CachedMetadataColumn column, ColumnRules rules, string search, OntologyMatch match, bool isModification,
        CancellationToken cancellationToken)
    {
        if (store is null)
        {
            return [];
        }

        var usual = OntologyTerms.DefaultFor(column.Name) is { } known ? new OntologySource(known.Type, known.TermType) : null;
        var own = OntologyNames.For(rules.OntologyType, column.Name, rules.OntologyFilters);
        foreach (var source in own.Append(usual).OfType<OntologySource>().Distinct())
        {
            var found = await store.SearchAsync(source, search, match, ShownForColumn, cancellationToken).ConfigureAwait(false);
            if (found.Count > 0)
            {
                return [.. found.SelectMany(term => OntologyTerms.OptionsFor(TermChoice.Of(term), isModification))];
            }
        }

        return [];
    }

    public async Task<IReadOnlyList<SuggestedText>> SuggestNamesAsync(
        CachedMetadataColumn column, ColumnRules rules, string search, bool isModification, CancellationToken cancellationToken)
    {
        if (store is null)
        {
            return [];
        }

        var found = new List<SuggestedText>();
        foreach (var source in rules.Ontologies.SelectMany(name => OntologyNames.For(name, column.Name)).Distinct())
        {
            var terms = await store.SearchAsync(source, search, OntologyMatch.Contains, ShownForSource, cancellationToken).ConfigureAwait(false);
            found.AddRange(isModification
                ? terms.SelectMany(term => OntologyTerms.OptionsFor(TermChoice.Of(term), isModification: true))
                : terms.Select(term => new SuggestedText(
                    term.Title, term.Title, $"{term.CommonName ?? term.Accession ?? term.Title} · {ReferenceTables.NameOf(term.Database)}")));
        }

        return isModification ? found : [.. found.DistinctBy(option => (option.Value, option.Detail)).Take(ShownForDocument)];
    }

    public async Task CheckAsync(TermVerdicts verdicts, IEnumerable<(ColumnRules Rules, string Value)> values, CancellationToken cancellationToken)
    {
        if (store is null)
        {
            return;
        }

        try
        {
            var imported = await store.ImportsAsync(cancellationToken).ConfigureAwait(false);
            if (imported.Count == 0)
            {
                return;
            }

            var candidates = values
                .Select(entry => (entry.Rules, Value: entry.Value.Trim()))
                .Where(entry => entry.Rules.Ontologies.Count > 0 && entry.Value.Length >= OntologySearch.MinimumLength
                    && !ColumnRules.IsStructured(entry.Value) && !verdicts.Has(entry.Rules, entry.Value))
                .GroupBy(entry => string.Join('/', entry.Rules.Ontologies));
            foreach (var group in candidates)
            {
                var sources = group.First().Rules.Ontologies.Select(name => OntologyNames.For(name, "")).ToList();
                var databases = sources.SelectMany(source => source).Select(source => source.Database).Where(imported.ContainsKey).Distinct().ToList();
                if (sources.Any(source => !source.Any(one => imported.ContainsKey(one.Database))))
                {
                    continue;
                }

                var texts = group.Select(entry => entry.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                var found = await store.FindAsync(databases, texts, cancellationToken).ConfigureAwait(false);
                foreach (var text in texts)
                {
                    verdicts.Add(group.First().Rules, text, found.Contains(text));
                }
            }
        }
        catch (SyncException)
        {
        }
    }
}

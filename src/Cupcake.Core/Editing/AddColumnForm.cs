using Cupcake.Core.Browsing;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Networking;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;
using System.Globalization;

namespace Cupcake.Core.Editing;

internal sealed class AddColumnForm(BrowseSource source, long tableId)
{
    private const string Column = "column";
    private const string Schema = "schema";
    private const string Version = "version";
    private const string Templates = "templates";
    private const int MinimumSearch = 3;
    private const int SchemasShown = 3;
    private const string Limit = "20";

    public EditForm Open() => new()
    {
        Title = "Add Column",
        Message = "Type at least three letters, then choose a column from the list. Columns follow the schemas this table was made from.",
        SubmitLabel = "Add",
        Fields =
        [
            new TextField(Column, "Column") { IsRequired = true, Search = SearchAsync },
            new TextField(Schema, "Another schema (optional)"),
            new LinkField(Templates, "Manage My Templates…", new RecordLink.ColumnTemplates()),
        ],
        Submit = async (values, token) =>
        {
            var (name, schema) = (values.Text(Column), values.Text(Schema));
            var versions = Choose(
                await WithOfflineAsync(() => FindAsync(name, token), () => FindOfflineAsync(name, token)).ConfigureAwait(false),
                schema,
                await TableSchemasAsync(token).ConfigureAwait(false));
            switch (versions.Count)
            {
                case 0:
                    throw new SyncException(schema.Length > 0
                        ? $"There is no column \"{name}\" in the schema \"{schema}\"."
                        : $"There is no column template for \"{name}\". Choose a column from the list.");
                case 1:
                    await AddAsync(versions[0], token).ConfigureAwait(false);
                    return new EditResult();
                default:
                    return new EditResult { Next = ChooseVersion(name, versions) };
            }
        },
    };

    private static IReadOnlyList<ColumnVersion> Choose(
        IReadOnlyList<ColumnVersion> versions, string schema, IReadOnlySet<string> tableSchemas)
    {
        if (schema.Length > 0)
        {
            return [.. versions.Where(version => version.Schema.Equals(schema, StringComparison.OrdinalIgnoreCase))];
        }

        return versions.Any(version => tableSchemas.Contains(version.Schema))
            ? [.. versions.Where(version => version.IsMine || tableSchemas.Contains(version.Schema))]
            : versions;
    }

    private EditForm ChooseVersion(string name, IReadOnlyList<ColumnVersion> versions)
    {
        var ordered = versions.OrderBy(version => version.Schema.Length == 0).ThenBy(version => version.Schema, StringComparer.OrdinalIgnoreCase).ToList();
        var repeated = ordered.GroupBy(version => version.Schema).Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet();
        return new EditForm
        {
            Title = "Choose Schema",
            Message = $"There is more than one version of \"{name}\".",
            SubmitLabel = "Add",
            Fields =
            [
                new ChoiceField(
                    Version, "Schema", [.. ordered.Select((version, index) => new FormOption(index.ToString(CultureInfo.InvariantCulture), LabelOf(version)))])
                {
                    IsRequired = true,
                },
            ],
            Submit = async (values, token) =>
            {
                await AddAsync(ordered[int.Parse(values.Choice(Version)!, CultureInfo.InvariantCulture)], token).ConfigureAwait(false);
                return new EditResult();
            },
        };

        string LabelOf(ColumnVersion version) =>
            version.Schema.Length == 0 ? $"{version.TemplateName} (no schema)"
            : repeated.Contains(version.Schema) ? $"{version.Schema} ({version.TemplateName})"
            : version.Schema;
    }

    private Task AddAsync(ColumnVersion version, CancellationToken cancellationToken) => source.OnServerAsync(
        async (connection, services, running) =>
        {
            try
            {
                await services.Columns.SendColumnAsync(version.ToPayload(tableId, null), running).ConfigureAwait(false);
            }
            catch (ApiTransportException)
            {
                await connection.SaveAsync(context => AddLaterAsync(context, version, running), running).ConfigureAwait(false);
                return;
            }

            try
            {
                await services.Columns.RefreshTableAsync(tableId, null, running).ConfigureAwait(false);
            }
            catch (ApiException)
            {
            }
        },
        cancellationToken);

    private async Task AddLaterAsync(NotebookContext context, ColumnVersion version, CancellationToken cancellationToken)
    {
        var lowest = await context.MetadataColumns.MinAsync(row => (long?)row.ServerId, cancellationToken).ConfigureAwait(false) ?? 0;
        var last = await context.MetadataColumns
            .Where(row => row.MetadataTableServerId == tableId)
            .MaxAsync(row => (int?)row.ColumnPosition, cancellationToken)
            .ConfigureAwait(false) ?? -1;
        var id = Math.Min(lowest, 0) - 1;
        context.Add(new CachedMetadataColumn
        {
            ServerId = id, MetadataTableServerId = tableId, Name = version.ColumnName, Type = version.ColumnType,
            OntologyType = version.OntologyType, Value = version.DefaultValue, ColumnPosition = last + 1,
            TemplateServerId = version.TemplateServerId,
        });
        await context.EnqueueAsync(version.ToPayload(tableId, id), Guid.NewGuid(), cancellationToken).ConfigureAwait(false);
    }

    private async Task<IReadOnlyList<ColumnVersion>> FindAsync(string name, CancellationToken cancellationToken)
    {
        IReadOnlyList<MetadataColumnTemplateDto> found = [];
        await source.OnServerAsync(
            async (connection, services, running) =>
            {
                found = await services.Columns.FindTemplatesAsync(name, running).ConfigureAwait(false);
                await services.Columns.LearnSchemasAsync(tableId, running).ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(false);
        return
        [
            .. found.Select(template => new ColumnVersion(
                template.ColumnName, template.ColumnType, template.OntologyType, template.DefaultValue, template.OwnSchema, template.Name)
            {
                TemplateServerId = template.Id,
                IsMine = template is { OwnSchema: "", CanEdit: true },
            }),
        ];
    }

    private async Task<IReadOnlyList<ColumnVersion>> FindOfflineAsync(string name, CancellationToken cancellationToken) =>
    [
        .. (await source.OfflineTerms.SearchTemplatesAsync(name, cancellationToken).ConfigureAwait(false))
            .Where(template => template.ColumnName.Equals(name, StringComparison.OrdinalIgnoreCase))
            .Select(template => new ColumnVersion(
                template.ColumnName, template.ColumnType, template.OntologyType, template.DefaultValue, template.SourceSchema ?? "", template.Name)),
    ];

    private Task<IReadOnlySet<string>> TableSchemasAsync(CancellationToken cancellationToken) => source.ReadAsync<IReadOnlySet<string>>(
        async (context, _) => (await context.MetadataColumns
            .Where(column => column.MetadataTableServerId == tableId)
            .Join(context.ColumnTemplateSchemas, column => column.TemplateServerId, known => known.TemplateServerId, (_, known) => known.SchemaName)
            .Where(schema => schema != "")
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false)).ToHashSet(StringComparer.OrdinalIgnoreCase),
        cancellationToken);

    private async Task<IReadOnlyList<SuggestedText>> SearchAsync(string search, CancellationToken cancellationToken)
    {
        if (search.Length < MinimumSearch)
        {
            return [];
        }

        var tableSchemas = await TableSchemasAsync(cancellationToken).ConfigureAwait(false);
        return await WithOfflineAsync(SearchOnServerAsync, SearchOfflineAsync).ConfigureAwait(false);

        async Task<IReadOnlyList<SuggestedText>> SearchOnServerAsync()
        {
            IReadOnlyList<GroupedColumnTemplateDto> found = [];
            await source.OnServerAsync(
                async (connection, _, running) => found = (await connection.Client.GetAsync<PaginatedResponse<GroupedColumnTemplateDto>>(
                    "column-templates/grouped_by_column/", [new("search", search), new("limit", Limit)], cancellationToken: running)
                    .ConfigureAwait(false)).Results,
                cancellationToken).ConfigureAwait(false);
            return [.. found.Select(group => Suggest(group.ColumnName, group.ColumnType, group.Schemas))];
        }

        async Task<IReadOnlyList<SuggestedText>> SearchOfflineAsync() =>
        [
            .. (await source.OfflineTerms.SearchTemplatesAsync(search, cancellationToken).ConfigureAwait(false))
                .GroupBy(template => (template.ColumnName, template.ColumnType))
                .Select(group => Suggest(
                    group.Key.ColumnName, group.Key.ColumnType,
                    [.. group.Select(template => template.SourceSchema ?? "").Where(schema => schema.Length > 0).Distinct()])),
        ];

        SuggestedText Suggest(string name, string type, IReadOnlyList<string> schemas)
        {
            List<string> own = [.. schemas.Where(tableSchemas.Contains)];
            var shown = own.Count > 0 ? own : schemas;
            return new SuggestedText(
                name, name, shown.Count == 0 ? type : shown.Count > SchemasShown ? $"{shown.Count} schemas" : string.Join(", ", shown));
        }
    }

    private async Task<IReadOnlyList<T>> WithOfflineAsync<T>(Func<Task<IReadOnlyList<T>>> online, Func<Task<IReadOnlyList<T>>> offline)
    {
        try
        {
            return await online().ConfigureAwait(false);
        }
        catch (ApiException)
        {
            if (await offline().ConfigureAwait(false) is { Count: > 0 } found)
            {
                return found;
            }

            throw;
        }
    }

    private sealed record ColumnVersion(
        string ColumnName, string ColumnType, string? OntologyType, string? DefaultValue, string Schema, string TemplateName)
    {
        public long? TemplateServerId { get; init; }

        public bool IsMine { get; init; }

        public AddMetadataColumnPayload ToPayload(long table, long? localColumn) =>
            new(table, ColumnName, ColumnType, OntologyType, DefaultValue, localColumn, TemplateServerId, Schema.Length > 0 ? Schema : null);
    }
}

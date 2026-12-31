using System.Globalization;
using Cupcake.Core.Browsing;
using Cupcake.Core.Browsing.Records;
using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Metadata;
using Cupcake.Core.Metadata.Sheets;
using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Editing;

internal sealed class MetadataForms(BrowseSource source)
{
    private const string Value = "value";
    private const string Years = "years";
    private const string Months = "months";
    private const string Days = "days";
    private const string Column = "column";
    private const string Schema = "schema";
    private const string Name = "name";
    private const string Type = "type";
    private const string Ontology = "ontology";
    private const string Mandatory = "mandatory";
    private const string Hidden = "hidden";
    private const string ReadOnly = "readonly";
    private const string StaffOnly = "staffOnly";
    private const string Description = "description";
    private const string Samples = "samples";
    private const string Group = "group";
    private const string Published = "published";
    private const string Locked = "locked";
    private const string Template = "template";
    private const int MinimumColumnSearch = 3;
    private const string Limit = "20";

    public async Task<EditForm> ValueAsync(long columnId, bool forSamples, int? sample, CancellationToken cancellationToken)
    {
        var (column, table, favourites) = await source.ReadAsync(
            async (context, viewer) =>
            {
                var (row, owner) = await MetadataTablePage.RequireEditableAsync(context, viewer, columnId, cancellationToken).ConfigureAwait(false);
                var known = await context.FavouriteMetadataOptions
                    .Where(option => option.Name == row.Name && !option.PendingDeletion && option.Value != null)
                    .Select(option => option.Value!)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);
                return (row, owner, known);
            },
            cancellationToken).ConfigureAwait(false);
        var keys = SdrfSyntax.KeysFor(column.Name, column.Type);
        var isAge = keys is null && SdrfSyntax.IsAge(column.Name, column.Type);
        var chosen = sample is { } number && number >= 1 && number <= table.SampleCount ? number : (int?)null;
        var current = chosen is { } one ? ColumnValues.BySample(column, table.SampleCount)[one - 1] : forSamples ? "" : ColumnValues.DefaultOf(column);
        var canStructure = current.Length == 0
            || (keys is not null ? SdrfSyntax.Parse(current, keys).Count > 0 : isAge && SdrfSyntax.ParseAge(current) is not null);
        var fields = keys is not null && canStructure ? KeyFields(column, keys, current)
            : isAge && canStructure ? AgeFields(current)
            : [ValueField(column, current, favourites)];
        var isStructured = canStructure && (keys is not null || isAge);
        return new EditForm
        {
            Title = forSamples && chosen is null ? "Edit Samples" : "Edit Value",
            Destination = column.Title,
            Message = chosen is not null ? $"Only sample {chosen} gets this value."
                : forSamples ? "Only the samples you name get this value."
                : ScopeOf(column, table.SampleCount),
            SubmitLabel = "Save",
            Fields = forSamples && chosen is null
                ? [new TextField(Samples, $"Samples (1 to {table.SampleCount}, for example 1-3, 5)") { IsRequired = true }, .. fields]
                : fields,
            Submit = async (values, token) =>
            {
                var value = !isStructured ? values.Text(Value)
                    : keys is not null ? SdrfSyntax.Format(keys, key => values.Text(key))
                    : string.Create(CultureInfo.InvariantCulture, $"{Whole(values, Years)}Y{Whole(values, Months)}M{Whole(values, Days)}D");
                return new EditResult { Changed = await SaveValueAsync(columnId, forSamples ? SamplesIn(values) : null, value, token).ConfigureAwait(false) };
            },
            Check = values => forSamples && SamplesIn(values).Count == 0 ? $"Enter sample numbers from 1 to {table.SampleCount}."
                : isStructured && isAge
                && new[] { Years, Months, Days }.Any(key => values.Number(key) is < 0 or > 1000 || (values.Number(key) is { } part && !double.IsInteger(part)))
                ? "Enter the age in whole numbers."
                : null,
        };

        IReadOnlyList<int> SamplesIn(FormValues values) => chosen is { } only ? [only] : ChosenSamples(values, table);
    }

    public EditForm AddColumn(long tableId) => new()
    {
        Title = "Add Column",
        Message = "Type at least three letters, then choose a column from the list.",
        SubmitLabel = "Add",
        Fields =
        [
            new TextField(Column, "Column") { IsRequired = true, Search = SearchColumnsAsync },
            new TextField(Schema, "Schema (optional)"),
        ],
        Submit = async (values, token) =>
        {
            await source.OnServerAsync(
                async (connection, services, running) =>
                {
                    var template = await FindTemplateAsync(connection, values.Text(Column), values.Text(Schema), running).ConfigureAwait(false);
                    try
                    {
                        await services.Columns.SendColumnAsync(
                            new AddMetadataColumnPayload(
                                tableId, template.ColumnName, template.ColumnType, template.OntologyType, template.DefaultValue),
                            running).ConfigureAwait(false);
                    }
                    catch (ApiTransportException)
                    {
                        await connection.SaveAsync(context => AddLaterAsync(context, tableId, template, running), running).ConfigureAwait(false);
                        return;
                    }

                    await services.Columns.RefreshTableAsync(tableId, null, running).ConfigureAwait(false);
                },
                token).ConfigureAwait(false);
            return new EditResult();
        },
    };

    public async Task<EditForm> ColumnAsync(long columnId, CancellationToken cancellationToken)
    {
        var column = await ReadColumnAsync(columnId, cancellationToken).ConfigureAwait(false);
        RowList<string> types = ["characteristics", "comment", "factor value", "source name", "special"];
        return new EditForm
        {
            Title = "Column Settings",
            SubmitLabel = "Save",
            Fields =
            [
                new TextField(Name, "Name (SDRF)", column.Name) { IsRequired = true },
                new ChoiceField(
                    Type,
                    "Type",
                    [.. (types.Contains(column.Type) ? types : types.Append(column.Type)).Select(type => new FormOption(type, type))],
                    column.Type) { IsRequired = true },
                new TextField(Ontology, "Ontology type (optional)", column.OntologyType ?? ""),
                new SwitchField(Mandatory, "Mandatory", column.Mandatory),
                new SwitchField(Hidden, "Hidden", column.Hidden),
                new SwitchField(ReadOnly, "Read only", column.Readonly),
                new SwitchField(StaffOnly, "Staff only", column.StaffOnly),
            ],
            Submit = async (values, token) =>
            {
                await source.OnServerAsync(
                    async (connection, services, running) =>
                    {
                        await connection.PatchAsync<UpdateMetadataColumnRequest, MetadataColumnDto>(
                            $"metadata-columns/{columnId}/",
                            new UpdateMetadataColumnRequest
                            {
                                Name = values.Text(Name), Type = values.Choice(Type), OntologyType = values.Text(Ontology),
                                Mandatory = values.IsOn(Mandatory), Hidden = values.IsOn(Hidden), Readonly = values.IsOn(ReadOnly),
                                StaffOnly = values.IsOn(StaffOnly),
                            },
                            running).ConfigureAwait(false);
                        await services.Columns.RefreshTableAsync(column.MetadataTableServerId, null, running).ConfigureAwait(false);
                    },
                    token).ConfigureAwait(false);
                return new EditResult();
            },
        };
    }

    public async Task<EditForm> RemoveColumnAsync(long columnId, CancellationToken cancellationToken)
    {
        var column = await ReadColumnAsync(columnId, cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Remove Column?",
            Message = $"\"{column.Name}\" and its values will be removed for every sample. This can't be undone.",
            SubmitLabel = "Remove",
            IsDestructive = true,
            Submit = async (_, token) =>
            {
                await source.OnServerAsync(
                    async (connection, services, running) =>
                    {
                        await connection.PostAsync<RemoveColumnRequest, RemoveColumnResponse>(
                            $"metadata-tables/{column.MetadataTableServerId}/remove_column/", new RemoveColumnRequest { ColumnId = columnId }, running)
                            .ConfigureAwait(false);
                        await connection.SaveAsync(
                            async context => context.RemoveRange(
                                (await context.OutboxEntries.ToListAsync(running).ConfigureAwait(false))
                                    .Where(entry => MetadataEdit.IsEdit(entry) && MetadataEdit.From(entry).ColumnServerId == columnId)),
                            running).ConfigureAwait(false);
                        await services.Columns.RefreshTableAsync(column.MetadataTableServerId, null, running).ConfigureAwait(false);
                    },
                    token).ConfigureAwait(false);
                return new EditResult();
            },
        };
    }

    public async Task<EditForm> TableAsync(long tableId, CancellationToken cancellationToken)
    {
        MetadataTableDto? table = null;
        await source.OnServerAsync(
            async (connection, _, running) =>
                table = await connection.GetAsync<MetadataTableDto>($"metadata-tables/{tableId}/", running).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
        var groups = await source.ReadAsync(
            (context, _) => context.LabGroups.OrderBy(row => row.Name).ToListAsync(cancellationToken), cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Edit Table",
            SubmitLabel = "Save",
            Fields =
            [
                new TextField(Name, "Name", table!.Name) { IsRequired = true },
                new TextField(Description, "Description (optional)", table.Description ?? "") { IsMultiline = true },
                new NumberField(Samples, "Number of samples", table.SampleCount) { IsRequired = true },
                new ChoiceField(
                    Group,
                    "Lab group",
                    [
                        new FormOption("", "None"),
                        .. groups.Select(row => new FormOption(Text(row.ServerId), row.Name)),
                        .. table.LabGroup is { } current && groups.All(row => row.ServerId != current)
                            ? [new FormOption(Text(current), table.LabGroupName ?? Text(current))]
                            : Array.Empty<FormOption>(),
                    ],
                    table.LabGroup is { } selected ? Text(selected) : ""),
                new SwitchField(Published, "Published", table.IsPublished),
                new SwitchField(Locked, "Locked", table.IsLocked),
            ],
            Check = SampleCountProblem,
            Submit = async (values, token) =>
            {
                var count = (int)values.Number(Samples)!.Value;
                var topic = Text(count);
                await source.OnServerAsync(
                    async (connection, services, running) =>
                    {
                        try
                        {
                            await connection.PatchAsync<UpdateMetadataTableRequest, MetadataTableDto>(
                                $"metadata-tables/{tableId}/",
                                new UpdateMetadataTableRequest
                                {
                                    Name = values.Text(Name), Description = values.Text(Description), SampleCount = count,
                                    SampleCountConfirmed = values.ConfirmedTopic == topic ? true : null,
                                    LabGroup = long.TryParse(values.Choice(Group), CultureInfo.InvariantCulture, out var group) ? group : null,
                                    IsPublished = values.IsOn(Published), IsLocked = values.IsOn(Locked),
                                },
                                running).ConfigureAwait(false);
                        }
                        catch (ApiHttpException exception) when (
                            values.ConfirmedTopic != topic && exception.Body.AsSpan().IndexOf("sample_count_confirmation_details"u8) >= 0)
                        {
                            throw new ConfirmationNeededException(
                                $"Reducing the sample count to {count} removes the values of the samples after it. This can't be undone.",
                                "Reduce Anyway",
                                topic);
                        }

                        await services.Columns.RefreshTableAsync(tableId, null, running).ConfigureAwait(false);
                    },
                    token).ConfigureAwait(false);
                return new EditResult();
            },
        };
    }

    public async Task<EditForm> RemoveSamplesAsync(long tableId, CancellationToken cancellationToken)
    {
        var table = await source.ReadAsync((context, _) => RequireTableAsync(context, tableId, cancellationToken), cancellationToken)
            .ConfigureAwait(false);
        return new EditForm
        {
            Title = "Remove Samples",
            Message = $"This table has {table.SampleCount} samples. Their values are removed for every column, and later samples move up. This can't be undone.",
            SubmitLabel = "Remove",
            IsDestructive = true,
            Fields = [new TextField(Samples, "Samples (for example 1-3, 5)") { IsRequired = true }],
            Check = values => ChosenSamples(values, table).Count switch
            {
                0 => $"Enter sample numbers from 1 to {table.SampleCount}.",
                var count when count >= table.SampleCount => "A table needs at least one sample.",
                _ => null,
            },
            Submit = async (values, token) =>
            {
                await source.OnServerAsync(
                    async (connection, services, running) =>
                    {
                        await connection.PostAsync<RemoveSamplesRequest, SamplesRemovedResponse>(
                            $"metadata-tables/{tableId}/remove_samples/", new RemoveSamplesRequest { SampleIndices = ChosenSamples(values, table) }, running)
                            .ConfigureAwait(false);
                        await services.Columns.RefreshTableAsync(tableId, null, running).ConfigureAwait(false);
                    },
                    token).ConfigureAwait(false);
                return new EditResult();
            },
        };
    }

    public async Task<EditForm> CreateAsync(Guid jobClientId, CancellationToken cancellationToken)
    {
        var (job, templates) = await source.ReadAsync(
            async (context, _) => (
                await context.RequireAsync<CachedInstrumentJob>(jobClientId, cancellationToken).ConfigureAwait(false),
                await context.MetadataTableTemplates.OrderBy(row => row.Name).ToListAsync(cancellationToken).ConfigureAwait(false)),
            cancellationToken).ConfigureAwait(false);
        InstrumentJobDetailsDto? details = null;
        await source.OnServerAsync(
            async (connection, _, running) =>
                details = await connection.GetAsync<InstrumentJobDetailsDto>($"instrument-jobs/{job.ServerId}/", running).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Create Metadata Table",
            Destination = Labels.JobName(job.JobName),
            SubmitLabel = "Create",
            Fields =
            [
                new NumberField(Samples, "Number of samples", details!.SampleNumber) { IsRequired = true },
                new ChoiceField(
                    Template,
                    "Template",
                    [
                        .. templates.OrderBy(row => CategoryOf(row, job)).Select(row => new FormOption(
                            Text(row.ServerId), $"{row.Name} ({CategoryOf(row, job) switch { 0 => "personal", 1 => "job's lab group", _ => "shared" }}, {row.ColumnCount} columns)")),
                    ])
                {
                    IsRequired = true, EmptyMessage = "No metadata table templates are available.",
                },
            ],
            Check = SampleCountProblem,
            Submit = async (values, token) =>
            {
                RecordLink? created = null;
                await source.OnServerAsync(
                    async (connection, services, running) =>
                    {
                        var reply = await connection.PostAsync<CreateMetadataFromTemplateRequest, CreateMetadataFromTemplateResponse>(
                            $"instrument-jobs/{job.ServerId}/create_metadata_from_template/",
                            new CreateMetadataFromTemplateRequest
                            {
                                TemplateId = long.Parse(values.Choice(Template)!, CultureInfo.InvariantCulture),
                                SampleCount = (int)values.Number(Samples)!.Value,
                            },
                            running).ConfigureAwait(false);
                        await services.Jobs.RefreshAsync(job.ServerId!.Value, running).ConfigureAwait(false);
                        await services.Columns.RefreshTableAsync(reply.MetadataTable.Id, jobClientId, running).ConfigureAwait(false);
                        created = new RecordLink.MetadataTable(reply.MetadataTable.Id);
                    },
                    token).ConfigureAwait(false);
                return new EditResult(created);
            },
        };
    }

    private static IReadOnlyList<int> ChosenSamples(FormValues values, CachedMetadataTable table) =>
        [.. SampleIndexes.Read(values.Text(Samples), table.SampleCount).Distinct().Order()];

    private static string? SampleCountProblem(FormValues values) =>
        values.Number(Samples) is >= 1 and <= int.MaxValue and var count && double.IsInteger(count)
            ? null
            : "The number of samples has to be a whole number of 1 or more.";

    private static Task SendSamplesLaterAsync(
        NotebookContext context, CachedMetadataColumn column, IReadOnlyList<int> samples, string value, CancellationToken cancellationToken) =>
        samples.Count == 1
            ? context.EnqueueColumnValueAsync(
                new UpdateMetadataColumnValuePayload(
                    column.ServerId, column.MetadataTableServerId, value, samples, ColumnValueUpdateType.SampleSpecific, column.UpdatedAt),
                cancellationToken)
            : context.EnqueueSampleValuesAsync(
                new BulkUpdateMetadataColumnValuesPayload(
                    column.ServerId, column.MetadataTableServerId, [.. samples.Select(sample => new SampleValue(sample, value))], column.UpdatedAt),
                cancellationToken);

    private static async Task AddLaterAsync(
        NotebookContext context, long tableId, MetadataColumnTemplateDto template, CancellationToken cancellationToken)
    {
        var lowest = await context.MetadataColumns.MinAsync(row => (long?)row.ServerId, cancellationToken).ConfigureAwait(false) ?? 0;
        var last = await context.MetadataColumns
            .Where(row => row.MetadataTableServerId == tableId)
            .MaxAsync(row => (int?)row.ColumnPosition, cancellationToken)
            .ConfigureAwait(false) ?? -1;
        var id = Math.Min(lowest, 0) - 1;
        context.Add(new CachedMetadataColumn
        {
            ServerId = id, MetadataTableServerId = tableId, Name = template.ColumnName, Type = template.ColumnType,
            OntologyType = template.OntologyType, Value = template.DefaultValue, ColumnPosition = last + 1,
        });
        await context.EnqueueAsync(
            new AddMetadataColumnPayload(tableId, template.ColumnName, template.ColumnType, template.OntologyType, template.DefaultValue, id),
            Guid.NewGuid(),
            cancellationToken).ConfigureAwait(false);
    }

    private static int CategoryOf(CachedMetadataTableTemplate template, CachedInstrumentJob job) =>
        template.Visibility == "private" ? 0
        : template.Visibility == "group" && job.LabGroupServerId is { } group && template.LabGroupServerId == group ? 1
        : 2;

    private static string Text(long id) => id.ToString(CultureInfo.InvariantCulture);

    private static int Whole(FormValues values, string key) => (int)(values.Number(key) ?? 0);

    private static string ScopeOf(CachedMetadataColumn column, int sampleCount)
    {
        var changed = ColumnValues.SamplesWithoutOwnValue(column, sampleCount);
        return column.Modifiers.Count == 0 || changed.Count == sampleCount ? "Applies to every sample."
            : changed.Count == 0 ? "Every sample has its own value, so this only changes the column's default."
            : $"Applies to {ColumnValues.Describe(changed)}. The other samples keep their own values.";
    }

    private static RowList<FormField> AgeFields(string current)
    {
        var age = SdrfSyntax.ParseAge(current);
        return [new NumberField(Years, "Years", age?.Years), new NumberField(Months, "Months", age?.Months), new NumberField(Days, "Days", age?.Days)];
    }

    private static async Task<MetadataColumnTemplateDto> FindTemplateAsync(
        SyncConnection connection, string name, string schema, CancellationToken cancellationToken)
    {
        List<KeyValuePair<string, string>> query = [new("search", name), new("limit", Limit)];
        if (schema.Length > 0)
        {
            query.Add(new("source_schema", schema));
        }

        var found = await connection.Client.GetAsync<PaginatedResponse<MetadataColumnTemplateDto>>(
            "column-templates/", query, cancellationToken: cancellationToken).ConfigureAwait(false);
        return found.Results.FirstOrDefault(row => row.ColumnName.Equals(name, StringComparison.OrdinalIgnoreCase))
            ?? throw new SyncException(schema.Length > 0
                ? $"There is no column \"{name}\" in the schema \"{schema}\"."
                : $"There is no column template for \"{name}\". Choose a column from the list.");
    }

    internal static async Task<CachedMetadataColumn> RequireColumnAsync(NotebookContext context, long id, CancellationToken cancellationToken) =>
        await context.MetadataColumns.FirstOrDefaultAsync(row => row.ServerId == id, cancellationToken).ConfigureAwait(false)
        ?? throw new SyncException(RowQueries.MissingRow);

    internal static async Task<CachedMetadataTable> RequireTableAsync(NotebookContext context, long id, CancellationToken cancellationToken) =>
        await context.MetadataTables.FirstOrDefaultAsync(row => row.ServerId == id, cancellationToken).ConfigureAwait(false)
        ?? throw new SyncException(RowQueries.MissingRow);

    private TextField ValueField(CachedMetadataColumn column, string current, IEnumerable<string> favourites)
    {
        var rules = ColumnRules.Of(column);
        return new TextField(Value, "Value", current)
        {
            Suggestions = [.. rules.AllowedValues.Concat(favourites).Append(ColumnValues.NotApplicable).Append(ColumnValues.NotAvailable).Distinct()],
            Search = SearchFor(column, isModification: false),
            Warning = rules.ProblemWith,
        };
    }

    private RowList<FormField> KeyFields(CachedMetadataColumn column, RowList<SdrfKey> keys, string current)
    {
        var parsed = SdrfSyntax.Parse(current, keys);
        return
        [
            .. keys.Select(key => new TextField(key.Key, key.Label, parsed.GetValueOrDefault(key.Key) ?? "")
            {
                Suggestions = key.Options,
                Search = key.Key == SdrfSyntax.Name && keys == SdrfSyntax.Modification ? SearchFor(column, isModification: true) : null,
            }),
        ];
    }

    private TextSearch? SearchFor(CachedMetadataColumn column, bool isModification) =>
        source.Sync is null || !OntologyTerms.AppliesTo(column)
            ? null
            : async (search, cancellationToken) =>
            {
                IReadOnlyList<OntologySuggestionDto> found = [];
                await source.OnServerAsync(
                    async (connection, _, running) =>
                        found = await OntologyTerms.SearchAsync(connection, column, search, running).ConfigureAwait(false),
                    cancellationToken).ConfigureAwait(false);
                return [.. found.SelectMany(term => OntologyTerms.OptionsFor(term, isModification))];
            };

    private async Task<IReadOnlyList<SuggestedText>> SearchColumnsAsync(string search, CancellationToken cancellationToken)
    {
        if (search.Length < MinimumColumnSearch)
        {
            return [];
        }

        IReadOnlyList<GroupedColumnTemplateDto> found = [];
        await source.OnServerAsync(
            async (connection, _, running) => found = (await connection.Client.GetAsync<PaginatedResponse<GroupedColumnTemplateDto>>(
                "column-templates/grouped_by_column/", [new("search", search), new("limit", Limit)], cancellationToken: running)
                .ConfigureAwait(false)).Results,
            cancellationToken).ConfigureAwait(false);
        return
        [
            .. found.SelectMany(group => (group.Schemas.Count == 0 ? [""] : group.Schemas).Select(schema =>
                new SuggestedText(group.ColumnName, group.ColumnName, schema.Length > 0 ? schema : group.ColumnType)
                {
                    Fills = [new FormOption(Schema, schema)],
                })),
        ];
    }

    private Task<CachedMetadataColumn> ReadColumnAsync(long id, CancellationToken cancellationToken) =>
        source.ReadAsync((context, _) => RequireColumnAsync(context, id, cancellationToken), cancellationToken);

    private async Task<SheetEdit> SaveValueAsync(
        long columnId, IReadOnlyList<int>? samples, string value, CancellationToken cancellationToken)
    {
        SheetEdit? changed = null;
        await source.WriteAsync(async context => changed = await ChangeValueAsync(context, columnId, samples, value, cancellationToken).ConfigureAwait(false), cancellationToken)
            .ConfigureAwait(false);
        return changed!;
    }

    private async Task<SheetEdit> ChangeValueAsync(
        NotebookContext context, long columnId, IReadOnlyList<int>? samples, string value, CancellationToken cancellationToken)
    {
        var column = await RequireColumnAsync(context, columnId, cancellationToken).ConfigureAwait(false);
        var count = (await RequireTableAsync(context, column.MetadataTableServerId, cancellationToken).ConfigureAwait(false)).SampleCount;
        var before = ColumnValues.BySample(column, count);
        var changed = SheetEdit.From(
            $"Edit {column.Title}",
            (samples ?? ColumnValues.SamplesWithoutOwnValue(column, count))
                .Select(sample => (columnId, new SampleChange(sample, before[sample - 1], value))));
        if (samples is not null)
        {
            ColumnValues.SetSamples(column, samples, value);
            if (source.Sync is not null)
            {
                await SendSamplesLaterAsync(context, column, samples, value, cancellationToken).ConfigureAwait(false);
            }

            return changed;
        }

        if (ColumnValues.DefaultOf(column) == value)
        {
            return changed;
        }

        ColumnValues.SetDefault(column, value);
        if (source.Sync is not null)
        {
            await context.EnqueueColumnValueAsync(
                new UpdateMetadataColumnValuePayload(columnId, column.MetadataTableServerId, value, ExpectedUpdatedAt: column.UpdatedAt),
                cancellationToken).ConfigureAwait(false);
        }

        return changed;
    }
}

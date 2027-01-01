using System.Globalization;
using Cupcake.Core.Browsing;
using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Networking.Metadata;
using Cupcake.Core.Sync;

namespace Cupcake.Core.Editing;

internal sealed class TableColumnForms(BrowseSource source, TableFileForms files)
{
    private const string Algorithm = "algorithm";
    private const string UpdatesDefaults = "updatesDefaults";
    private const string UpdatesSamples = "updatesSamples";
    private const string Normalises = "normalises";
    private const string File = "file";
    private const string Mapping = "mapping";
    private const string Schemas = "schemas";
    private const string UsualSchema = "ms-proteomics";
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(1);

    public async Task<EditForm> OverrideAsync(long tableId, CancellationToken cancellationToken)
    {
        var table = await files.ReadAsync(tableId, cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Override Columns",
            SubmitLabel = "Continue",
            CanLeave = true,
            Destination = table.Name,
            Message = string.Join(
                "\n\n",
                new[]
                {
                    "Replace whole columns with the values in a TSV, CSV or Excel file that has one row per sample, in table order.",
                    table.Unsent("may clash with the values in the file"),
                }.Where(text => text.Length > 0)),
            Fields =
            [
                new FileField(File, "File", [".tsv", ".txt", ".csv", ".xlsx", ".xls", FileField.AnyExtension]) { IsRequired = true },
                new ChoiceField(
                    Algorithm,
                    "Initial mapping",
                    [.. Enum.GetValues<ColumnOverrideAlgorithm>().Select(choice => new FormOption(WireName(choice), choice.DisplayName()))],
                    WireName(ColumnOverrideAlgorithm.Name)) { IsRequired = true },
                new SwitchField(UpdatesDefaults, "Update default values", true),
                new SwitchField(UpdatesSamples, "Update per-sample values", true),
                new SwitchField(Normalises, "Normalise ontology terms when applying", true),
            ],
            Submit = async (values, token) =>
            {
                var path = values.Text(File);
                var file = new OverrideFile(
                    tableId,
                    Path.GetFileName(path),
                    await TableFileForms.ReadFileAsync(path, token).ConfigureAwait(false),
                    new ColumnOverrideOptions
                    {
                        UpdateValue = values.IsOn(UpdatesDefaults), UpdateModifiers = values.IsOn(UpdatesSamples),
                        NormalizeOntology = values.IsOn(Normalises),
                    });
                if (file.Data.Length == 0)
                {
                    throw new SyncException("That file is empty.");
                }

                var suggestion = await SendAsync<ColumnOverrideSuggestion>(
                    file, "suggest_column_mapping", form => form.AddField("algorithm", values.Choice(Algorithm)!), token).ConfigureAwait(false);
                return new EditResult { Next = Map(file, suggestion) };
            },
        };
    }

    public async Task<EditForm> ReorderAsync(long tableId, CancellationToken cancellationToken)
    {
        var table = await files.ReadAsync(tableId, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<ServerSchemaDto> schemas = [];
        await source.OnServerAsync(
            async (connection, _, running) => schemas = (await connection.Client.GetAsync<PaginatedResponse<ServerSchemaDto>>(
                "schemas/", [new("limit", "200"), new("is_active", "true")], cancellationToken: running).ConfigureAwait(false)).Results,
            cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Reorder by Schema",
            SubmitLabel = "Reorder",
            CanLeave = true,
            Destination = table.Name,
            Message = "Columns move into the order the chosen SDRF schemas define. Columns no schema mentions keep their order at the end.",
            Fields =
            [
                new ChecklistField(
                    Schemas,
                    "Schemas",
                    [
                        .. schemas
                            .OrderBy(schema => schema.UsableAlone != true)
                            .ThenBy(schema => schema.Title, StringComparer.Ordinal)
                            .Select(schema => new FormOption(Text(schema.Id), schema.Title)),
                    ],
                    [.. schemas.Where(schema => schema.Name == UsualSchema).Take(1).Select(schema => Text(schema.Id))])
                {
                    IsRequired = true, EmptyMessage = "The server offers no schemas.",
                },
            ],
            Submit = async (values, token) =>
            {
                var request = new ReorderBySchemaRequest
                {
                    SchemaIds = [.. values.Chosen(Schemas).Select(id => long.Parse(id, CultureInfo.InvariantCulture))],
                };
                var id = await files.StartAsync(
                    tableId,
                    "Reordering",
                    async (connection, running) => (await connection.PostAsync<ReorderBySchemaRequest, TaskQueuedResponse>(
                        $"metadata-tables/{tableId}/reorder_columns_by_schema_async/", request, running).ConfigureAwait(false)).TaskId
                        ?? throw new SyncException("The server did not start the task."),
                    token).ConfigureAwait(false);
                await FinishAsync(id, token).ConfigureAwait(false);
                return new EditResult { Refreshes = true };
            },
        };
    }

    private static string WireName(ColumnOverrideAlgorithm algorithm) => algorithm switch
    {
        ColumnOverrideAlgorithm.Name => "name",
        ColumnOverrideAlgorithm.Position => "position",
        ColumnOverrideAlgorithm.None => "none",
        _ => throw new ArgumentOutOfRangeException(nameof(algorithm), algorithm, null),
    };

    private static string Text(long id) => id.ToString(CultureInfo.InvariantCulture);

    private static string Flag(bool value) => value ? "true" : "false";

    private static string MediaType(string name) => Path.GetExtension(name).ToUpperInvariant() switch
    {
        ".CSV" => "text/csv",
        ".XLSX" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        ".XLS" => "application/vnd.ms-excel",
        _ => "text/tab-separated-values",
    };

    private static string Summary(ColumnOverrideSuggestion suggestion, ColumnOverrideMapping mapping)
    {
        var used = string.Create(
            CultureInfo.CurrentCulture,
            $"{mapping.MappedCount} of {mapping.Headers.Count} file columns will be used, {mapping.NewColumnCount} as new columns.");
        return suggestion is { FileRowCount: { } rows, TableSampleCount: { } samples }
            ? string.Create(CultureInfo.CurrentCulture, $"{rows} rows in the file, {samples} samples in the table. {used}")
            : used;
    }

    private static FormPreview Describe(ColumnOverridePreview changes)
    {
        var isEmpty = changes.ColumnsMatched.Count + changes.ColumnsToAdd.Count == 0;
        return new FormPreview(
            isEmpty ? "No columns would change." : "",
            [
                .. Group("Warnings", false, changes.Warnings.Select(warning => new PreviewLine(warning, "", "", BadgeTone.Caution))),
                .. Group("Columns to update", true, changes.ColumnsMatched.Select(column => new PreviewLine(
                    column.ColumnName ?? column.FileHeader ?? "Column", Default(column.NewValue), Samples(column.NewModifiers), BadgeTone.Neutral))),
                .. Group("Columns to add", true, changes.ColumnsToAdd.Select(column => new PreviewLine(
                    column.FileHeader ?? "Column", Default(column.NewValue), column.Warning ?? "", BadgeTone.Neutral))),
            ])
        {
            CanSubmit = !isEmpty,
        };

        static IEnumerable<PreviewLine> Group(string title, bool isCounted, IEnumerable<PreviewLine> lines)
        {
            var rows = lines.ToList();
            return rows.Count == 0
                ? []
                : rows.Prepend(new PreviewLine(
                    isCounted ? string.Create(CultureInfo.CurrentCulture, $"{title} ({rows.Count})") : title, "", "", BadgeTone.Neutral) { IsHeading = true });
        }

        static string Default(string? value) => string.IsNullOrEmpty(value) ? "" : $"Default: {value}";

        static string Samples(IReadOnlyList<ColumnOverrideModifier>? modifiers) =>
            string.Join("; ", (modifiers ?? []).Select(modifier => $"samples {modifier.Samples}: {modifier.Value}"));
    }

    private EditForm Map(OverrideFile file, ColumnOverrideSuggestion suggestion) => new()
    {
        Title = "Override Columns",
        SubmitLabel = "Preview",
        CanLeave = true,
        ShowsPreviewFirst = true,
        Destination = file.Name,
        Fields = [new ColumnMappingField(Mapping, "Columns", new ColumnOverrideMapping(suggestion))],
        Preview = values => new FormPreview(Summary(suggestion, values.Mapping(Mapping)), []) { CanSubmit = values.Mapping(Mapping).MappedCount > 0 },
        Submit = async (values, token) =>
        {
            var mapping = values.Mapping(Mapping);
            var changes = await SendAsync<ColumnOverridePreview>(
                file, "preview_column_override", form => AddChoices(form, mapping, file.Options, normalises: false), token).ConfigureAwait(false);
            return new EditResult { Next = Confirm(file, mapping, changes) };
        },
    };

    private EditForm Confirm(OverrideFile file, ColumnOverrideMapping mapping, ColumnOverridePreview changes) => new()
    {
        Title = "Override Columns",
        SubmitLabel = "Apply",
        Destination = file.Name,
        Preview = _ => Describe(changes),
        Submit = async (_, token) =>
        {
            var applied = await SendAsync<ColumnOverrideCommitResult>(
                file, "commit_column_override", form => AddChoices(form, mapping, file.Options, file.Options.NormalizeOntology), token)
                .ConfigureAwait(false);
            await source.OnServerAsync(
                async (_, services, running) =>
                {
                    await services.Columns.RefreshTableAsync(file.TableId, null, running).ConfigureAwait(false);
                    await services.Columns.RefreshPoolsAsync(file.TableId, running).ConfigureAwait(false);
                },
                token).ConfigureAwait(false);
            return new EditResult
            {
                Refreshes = true,
                Report = new EditReport(
                    "Columns updated",
                    string.Create(CultureInfo.CurrentCulture, $"{applied.ColumnsUpdated ?? 0} updated, {applied.ColumnsAdded ?? 0} added.\n{applied.Message}")
                        .TrimEnd()),
            };
        },
    };

    private static void AddChoices(MultipartForm form, ColumnOverrideMapping mapping, ColumnOverrideOptions options, bool normalises) => form
        .AddField("column_mapping", mapping.WireJson())
        .AddField("update_value", Flag(options.UpdateValue))
        .AddField("update_modifiers", Flag(options.UpdateModifiers))
        .AddField("normalize_ontology", Flag(normalises));

    private async Task<T> SendAsync<T>(OverrideFile file, string action, Action<MultipartForm> addFields, CancellationToken cancellationToken)
    {
        var form = new MultipartForm().AddFile("file", file.Name, MediaType(file.Name), file.Data);
        addFields(form);
        T? reply = default;
        await source.OnServerAsync(
            async (connection, _, running) => reply = await connection.Client.SendMultipartAsync<T>(
                $"metadata-tables/{file.TableId}/{action}/", form, cancellationToken: running).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
        return reply!;
    }

    private async Task FinishAsync(string taskId, CancellationToken cancellationToken)
    {
        TableValidationTaskDto? task = null;
        while (true)
        {
            await source.OnServerAsync(
                async (_, services, running) =>
                {
                    task = await services.Tasks.ReadAsync(taskId, running).ConfigureAwait(false);
                    if (task.IsFinished)
                    {
                        await services.Tasks.SettleAsync(taskId, running).ConfigureAwait(false);
                    }
                },
                cancellationToken).ConfigureAwait(false);
            if (task!.IsFinished)
            {
                break;
            }

            await Task.Delay(CheckInterval, cancellationToken).ConfigureAwait(false);
        }

        if (!task.Status.Equals("SUCCESS", StringComparison.OrdinalIgnoreCase))
        {
            throw new SyncException(string.IsNullOrEmpty(task.ErrorMessage) ? "Reordering failed." : task.ErrorMessage);
        }
    }

    private sealed record OverrideFile(long TableId, string Name, byte[] Data, ColumnOverrideOptions Options);
}

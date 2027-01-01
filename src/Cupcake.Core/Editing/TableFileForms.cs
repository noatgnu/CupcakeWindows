using System.Globalization;
using System.Text;
using Cupcake.Core.Browsing;
using Cupcake.Core.Browsing.Records;
using Cupcake.Core.Metadata.Documents;
using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Editing;

internal sealed class TableFileForms(BrowseSource source)
{
    private const string Format = "format";
    private const string Sdrf = "sdrf";
    private const string Excel = "excel";
    private const string NamesTool = "namesTool";
    private const string File = "file";
    private const string ReplacesExisting = "replaces";
    private const string Scope = "scope";
    private const string UserColumns = "user_metadata";
    private const string ChecksFormat = "checksFormat";
    private const string IncludesPools = "includesPools";
    private const string SkipsOntology = "skipsOntology";
    private const string Schemas = "schemas";
    private const string UsualSchema = "ms-proteomics";
    private static readonly UTF8Encoding StrictText = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static EditForm Present(RecordLink link) => new()
    {
        Title = "Validate SDRF",
        SubmitLabel = "View Report",
        RunsAtOnce = true,
        Submit = (_, _) => Task.FromResult(new EditResult { Presents = link }),
    };

    public static EditForm Open(RecordLink link) => new()
    {
        Title = "Async Tasks",
        SubmitLabel = "Open",
        RunsAtOnce = true,
        Submit = (_, _) => Task.FromResult(new EditResult(link)),
    };

    public async Task<EditForm> ExportAsync(long tableId, CancellationToken cancellationToken)
    {
        var table = await ReadAsync(tableId, cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Export Table",
            SubmitLabel = "Export",
            Destination = table.Name,
            Message = table.Unsent("won't be in the file"),
            Fields =
            [
                new ChoiceField(Format, "Format", [new FormOption(Sdrf, "SDRF"), new FormOption(Excel, "Excel")], Sdrf) { IsRequired = true },
                new SwitchField(NamesTool, "Name Cupcake in the SDRF", source.Preferences?.NamesCupcakeInSdrf == true)
                {
                    ShownWhen = Format, ShownFor = [Sdrf],
                },
            ],
            Submit = async (values, token) =>
            {
                var isSdrf = values.Choice(Format) == Sdrf;
                var namesTool = isSdrf && values.IsOn(NamesTool);
                if (isSdrf && source.Preferences is { } preferences)
                {
                    preferences.NamesCupcakeInSdrf = namesTool;
                }

                var request = new AsyncExportRequest
                {
                    MetadataTableId = tableId,
                    MetadataColumnIds = table.ColumnIds,
                    SampleNumber = table.SampleCount,
                    IncludePools = table.HasPools,
                    IncludeAnnotationTool = namesTool,
                    AnnotationTool = namesTool ? AnnotationTool.Current : null,
                };
                await StartAsync(
                    tableId,
                    change: null,
                    async (connection, running) => (await connection.PostAsync<AsyncExportRequest, AsyncTaskCreatedResponse>(
                        isSdrf ? "async-export/sdrf_file/" : "async-export/excel_template/", request, running).ConfigureAwait(false)).TaskId,
                    token).ConfigureAwait(false);
                return new EditResult
                {
                    Refreshes = true,
                    Report = new EditReport("Export Queued", "Check Async Tasks for progress and to download the file."),
                };
            },
        };
    }

    public async Task<EditForm> ImportAsync(long tableId, CancellationToken cancellationToken)
    {
        var table = await ReadAsync(tableId, cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Import SDRF",
            SubmitLabel = "Import",
            Destination = table.Name,
            Message = table.Unsent("may clash with the imported values"),
            Fields =
            [
                new FileField(File, "SDRF file", [".tsv", ".txt", ".csv", FileField.AnyExtension]) { IsRequired = true },
                new SwitchField(ReplacesExisting, "Replace existing data", false),
                .. table.EditsStaffColumns
                    ?
                    [
                        new ChoiceField(
                            Scope,
                            "Columns to import",
                            [
                                new FormOption(UserColumns, "User columns only"),
                                new FormOption("staff_metadata", "Staff columns only"),
                                new FormOption("both", "All columns"),
                            ],
                            UserColumns) { IsRequired = true },
                    ]
                    : Array.Empty<FormField>(),
            ],
            Submit = async (values, token) =>
            {
                var path = values.Text(File);
                var data = await ReadTextAsync(path, token).ConfigureAwait(false);
                var replaces = values.IsOn(ReplacesExisting);
                var scope = values.Has(Scope) ? values.Choice(Scope)! : UserColumns;
                await StartAsync(
                    tableId,
                    change: "Importing",
                    async (connection, running) => (await connection.Client.SendMultipartAsync<AsyncTaskCreatedResponse>(
                        "async-import/sdrf_file/",
                        new MultipartForm()
                            .AddField("metadata_table_id", tableId.ToString(CultureInfo.InvariantCulture))
                            .AddField("replace_existing", replaces ? "true" : "false")
                            .AddField("import_type", scope)
                            .AddField("validate_ontologies", "true")
                            .AddField("apply_schema_templates", "false")
                            .AddFile("file", Path.GetFileName(path), "text/tab-separated-values", data),
                        cancellationToken: running).ConfigureAwait(false)).TaskId,
                    token).ConfigureAwait(false);
                return new EditResult
                {
                    Refreshes = true,
                    Report = new EditReport("Import Queued", "The table updates when the server has finished. Check Async Tasks for progress."),
                };
            },
        };
    }

    public async Task<EditForm> ValidateAsync(long tableId, TableValidationRequest? previous, CancellationToken cancellationToken)
    {
        var table = await ReadAsync(tableId, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<ValidationSchemaDto> schemas = [];
        await source.OnServerAsync(
            async (connection, _, running) => schemas = await connection.GetAsync<IReadOnlyList<ValidationSchemaDto>>(
                "async-validation/available_schemas/", running).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Validate SDRF",
            SubmitLabel = "Validate",
            Destination = table.Name,
            Message = string.Join(
                "\n\n",
                new[]
                {
                    "The server checks the table against the SDRF schemas you pick: required columns, column names, value formats and, unless you skip it, ontology terms.",
                    table.Unsent("won't be checked"),
                }.Where(text => text.Length > 0)),
            Fields =
            [
                new SwitchField(ChecksFormat, "Check SDRF format", previous?.ValidateSdrfFormat ?? true),
                new SwitchField(IncludesPools, "Include sample pools", previous?.IncludePools ?? true),
                new SwitchField(SkipsOntology, "Skip ontology lookups (faster)", previous?.SkipOntology ?? false),
                new ChecklistField(
                    Schemas,
                    "Schemas",
                    [
                        .. schemas
                            .OrderBy(schema => !(previous?.SchemaNames ?? [UsualSchema]).Contains(schema.Name))
                            .ThenBy(schema => schema.Title, StringComparer.CurrentCultureIgnoreCase)
                            .Select(schema => new FormOption(schema.Name, schema.Title) { Detail = (schema.Description ?? "").Trim() }),
                    ],
                    [.. (previous?.SchemaNames ?? [UsualSchema]).Where(name => schemas.Any(schema => schema.Name == name))])
                {
                    IsRequired = true, EmptyMessage = "The server offers no schemas.",
                },
            ],
            Submit = async (values, token) =>
            {
                var request = new TableValidationRequest
                {
                    MetadataTableId = tableId,
                    SchemaNames = [.. values.Chosen(Schemas).Order(StringComparer.Ordinal)],
                    SkipOntology = values.IsOn(SkipsOntology),
                    IncludePools = values.IsOn(IncludesPools),
                    ValidateSdrfFormat = values.IsOn(ChecksFormat),
                };
                var id = await StartAsync(
                    tableId,
                    change: null,
                    async (connection, running) => (await connection.PostAsync<TableValidationRequest, TaskQueuedResponse>(
                        "async-validation/metadata_table/", request, running).ConfigureAwait(false)).TaskId
                        ?? throw new SyncException("The server did not start the task."),
                    token).ConfigureAwait(false);
                return new EditResult { Presents = new RecordLink.ValidationReport(id, new RecordEdit.ValidateTable(tableId, request)) };
            },
        };
    }

    public EditForm Download(string taskId) => AtOnce("Download", async (tasks, token) => new EditResult
    {
        File = await tasks.DownloadAsync(taskId, token).ConfigureAwait(false),
    });

    public EditForm Retry(string taskId) => AtOnce("Retry", async (tasks, token) =>
    {
        await tasks.RetryAsync(taskId, token).ConfigureAwait(false);
        return new EditResult { Refreshes = true };
    });

    public EditForm Remove(string taskId, bool isFinished) => AtOnce(isFinished ? "Delete" : "Cancel", async (tasks, token) =>
    {
        await tasks.RemoveAsync(taskId, token).ConfigureAwait(false);
        return new EditResult { Refreshes = true };
    });

    public EditForm Clear() => AtOnce("Clear Completed", async (tasks, token) =>
    {
        await tasks.ClearAsync(token).ConfigureAwait(false);
        return new EditResult { Refreshes = true };
    });

    public async Task<string> StartAsync(long tableId, string? change, StartServerTask start, CancellationToken cancellationToken)
    {
        var id = "";
        await source.OnServerAsync(
            async (_, services, running) => id = await services.Tasks.StartAsync(tableId, change, start, running).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
        return id;
    }

    public Task<TableFacts> ReadAsync(long tableId, CancellationToken cancellationToken) => source.ReadAsync(
        async (context, viewer) =>
        {
            var table = await MetadataForms.RequireTableAsync(context, tableId, cancellationToken).ConfigureAwait(false);
            var columns = await context.MetadataColumns
                .Where(row => row.MetadataTableServerId == tableId)
                .OrderBy(row => row.ColumnPosition)
                .ThenBy(row => row.ServerId)
                .Select(row => row.ServerId)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            return new TableFacts(
                table.Name,
                table.SampleCount,
                [.. columns.Where(id => id > 0)],
                await context.SamplePools.AnyAsync(row => row.MetadataTableServerId == tableId, cancellationToken).ConfigureAwait(false),
                await MetadataTablePage.CanEditStaffColumnsAsync(context, viewer, table, cancellationToken).ConfigureAwait(false),
                columns.Any(id => id < 0) || await HasUnsentEditsAsync(context, columns, cancellationToken).ConfigureAwait(false));
        },
        cancellationToken);

    public static async Task<byte[]> ReadFileAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            var data = await System.IO.File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
            return data.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? data[Encoding.UTF8.Preamble.Length..] : data;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new SyncException("Cupcake can't read that file.", exception);
        }
    }

    private static async Task<byte[]> ReadTextAsync(string path, CancellationToken cancellationToken)
    {
        var data = await ReadFileAsync(path, cancellationToken).ConfigureAwait(false);
        try
        {
            return StrictText.GetString(data).AsSpan().IsWhiteSpace()
                ? throw new SyncException("That file is empty.")
                : data;
        }
        catch (DecoderFallbackException exception)
        {
            throw new SyncException("That isn't a text file Cupcake can import. Save the SDRF as tab-separated text in UTF-8.", exception);
        }
    }

    private EditForm AtOnce(string label, Func<ServerTaskSync, CancellationToken, Task<EditResult>> run) => new()
    {
        Title = label,
        SubmitLabel = label,
        RunsAtOnce = true,
        Submit = async (_, token) =>
        {
            var result = new EditResult();
            await source.OnServerAsync(async (_, services, running) => result = await run(services.Tasks, running).ConfigureAwait(false), token)
                .ConfigureAwait(false);
            return result;
        },
    };

    private static async Task<bool> HasUnsentEditsAsync(NotebookContext context, List<long> columns, CancellationToken cancellationToken) =>
        (await context.OutboxEntries.ToListAsync(cancellationToken).ConfigureAwait(false))
            .Where(MetadataEdit.IsEdit)
            .Any(entry => columns.Contains(MetadataEdit.From(entry).ColumnServerId));

    public sealed record TableFacts(
        string Name, int SampleCount, IReadOnlyList<long> ColumnIds, bool HasPools, bool EditsStaffColumns, bool HasUnsentEdits)
    {
        public string Unsent(string consequence) =>
            HasUnsentEdits ? $"Some changes to this table haven't reached the server yet. They {consequence}." : "";
    }
}

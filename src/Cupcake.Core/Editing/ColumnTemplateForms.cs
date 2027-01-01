using System.Globalization;
using Cupcake.Core.Browsing;
using Cupcake.Core.Browsing.Records;
using Cupcake.Core.Metadata;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Sync;

namespace Cupcake.Core.Editing;

internal sealed class ColumnTemplateForms(BrowseSource source)
{
    private const string Path = "column-templates/";
    private const string Name = "name";
    private const string Description = "description";
    private const string Category = "category";
    private const string Tags = "tags";
    private const string Column = "columnName";
    private const string Type = "type";
    private const string Position = "position";
    private const string Ontology = "ontology";
    private const string Default = "defaultValue";
    private const string Typeahead = "typeahead";
    private const string NotAvailable = "notAvailable";
    private const string Excel = "excel";
    private const string Visibility = "visibility";
    private const string LabGroup = "labGroup";
    private const string LabGroupOnly = "group";
    private const string People = "people";
    private const string Permission = "permission";
    private static readonly RowList<FormOption> Permissions = [new("view", "View"), new("use", "Use"), new("edit", "Edit")];

    public static RowList<string> ColumnTypes { get; } = ["characteristics", "comment", "factor_value", "source_name", "special"];

    public static string PermissionOf(string level) => Permissions.FirstOrDefault(option => option.Id == level)?.Label ?? level;

    public static RowList<FormOption> TypeOptions(string current) =>
        [.. (ColumnTypes.Contains(current) ? ColumnTypes : ColumnTypes.Append(current)).Select(type => new FormOption(type, type))];

    public static EditForm Open() => Opening("My Column Templates", new RecordLink.ColumnTemplates());

    public static EditForm OpenShares(RecordEdit.OpenColumnTemplateShares edit) =>
        Opening("Share", new RecordLink.ColumnTemplateShares(edit.ServerId, edit.Name));

    public Task<EditForm> NewAsync(CancellationToken cancellationToken) => FormAsync(null, cancellationToken);

    public async Task<EditForm> EditAsync(long id, CancellationToken cancellationToken) =>
        await FormAsync(await ReadAsync(id, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);

    public EditForm Duplicate(long id) => new()
    {
        Title = "Duplicate Template",
        SubmitLabel = "Duplicate",
        RunsAtOnce = true,
        Submit = async (_, token) =>
        {
            var template = await ReadAsync(id, token).ConfigureAwait(false);
            return await ChangeAsync(
                (connection, running) => connection.PostAsync<CreateColumnTemplateRequest, MetadataColumnTemplateDto>(
                    Path,
                    new CreateColumnTemplateRequest
                    {
                        Name = $"{template.Name} (Copy)", Description = template.Description, ColumnName = $"{template.ColumnName}_copy",
                        ColumnType = template.ColumnType, OntologyType = template.OntologyType, DefaultValue = template.DefaultValue,
                        DefaultPosition = template.DefaultPosition, LabGroup = template.LabGroup, Category = template.Category,
                        EnableTypeahead = template.EnableTypeahead, NotAvailable = template.NotAvailable,
                        ExcelValidation = template.ExcelValidation, Tags = template.Tags,
                    },
                    running),
                token).ConfigureAwait(false);
        },
    };

    public EditForm Delete(RecordEdit.DeleteColumnTemplate edit) => new()
    {
        Title = "Delete Template?",
        Message = $"“{edit.Name}” is no longer offered when you add a column. Columns already made from it stay as they are.",
        SubmitLabel = "Delete",
        IsDestructive = true,
        Submit = (_, token) => ChangeAsync((connection, running) => connection.DeleteAsync($"{Path}{edit.ServerId}/", running), token),
    };

    public EditForm Share(long id) => new()
    {
        Title = "Add Person",
        SubmitLabel = "Share",
        Fields =
        [
            new PeopleField(People, "People", []) { IsRequired = true, Search = PeopleDirectory.For(source) },
            new ChoiceField(Permission, "Permission", Permissions, "use") { IsRequired = true },
        ],
        Check = values => values.Chosen(People).Count == 0 ? "Choose at least one person." : null,
        Submit = (values, token) => ChangeAsync(
            async (connection, running) =>
            {
                foreach (var person in LabGroupOptions.ServerIds(values.Chosen(People)))
                {
                    await ShareAsync(connection, id, person, values.Choice(Permission)!, running).ConfigureAwait(false);
                }
            },
            token),
    };

    public EditForm ChangeShare(RecordEdit.ChangeColumnTemplateShare edit) => new()
    {
        Title = "Change Permission",
        Destination = edit.Person,
        SubmitLabel = "Save",
        Fields = [new ChoiceField(Permission, "Permission", Permissions, edit.Level) { IsRequired = true }],
        Submit = (values, token) => ChangeAsync(
            (connection, running) => ShareAsync(connection, edit.ServerId, edit.UserId, values.Choice(Permission)!, running), token),
    };

    public EditForm RemoveShare(RecordEdit.RemoveColumnTemplateShare edit) => new()
    {
        Title = "Stop Sharing?",
        Message = $"{edit.Person} will lose the access given to them on this template.",
        SubmitLabel = "Stop Sharing",
        IsDestructive = true,
        Submit = (_, token) => ChangeAsync(
            (connection, running) => connection.Client.SendAsync<UnshareColumnTemplateRequest, UnshareColumnTemplateResponse>(
                HttpMethod.Delete, $"{Path}{edit.ServerId}/unshare_template/", new UnshareColumnTemplateRequest { UserId = edit.UserId },
                cancellationToken: running),
            token),
    };

    private static EditForm Opening(string title, RecordLink link) => new()
    {
        Title = title,
        SubmitLabel = "Open",
        RunsAtOnce = true,
        Submit = (_, _) => Task.FromResult(new EditResult(link)),
    };

    private static Task ShareAsync(SyncConnection connection, long id, long person, string level, CancellationToken cancellationToken) =>
        connection.PostAsync<ShareColumnTemplateRequest, ShareColumnTemplateResponse>(
            $"{Path}{id}/share_template/", new ShareColumnTemplateRequest { UserId = person, PermissionLevel = level }, cancellationToken);

    private static CreateColumnTemplateRequest RequestFrom(FormValues values) => new()
    {
        Name = values.Text(Name),
        Description = TextOrNull(values, Description),
        ColumnName = values.Text(Column),
        ColumnType = values.Choice(Type)!,
        OntologyType = TextOrNull(values, Ontology),
        DefaultValue = TextOrNull(values, Default),
        DefaultPosition = (int?)values.Number(Position),
        Visibility = values.Choice(Visibility)!,
        LabGroup = values.Choice(Visibility) == LabGroupOnly ? ChosenGroup(values) : null,
        Category = TextOrNull(values, Category),
        EnableTypeahead = values.IsOn(Typeahead),
        NotAvailable = values.IsOn(NotAvailable),
        ExcelValidation = values.IsOn(Excel),
        Tags = [.. values.Text(Tags).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)],
    };

    private static string? TextOrNull(FormValues values, string key) => values.Text(key) is { Length: > 0 } text ? text : null;

    private static long? ChosenGroup(FormValues values) =>
        values.Choice(LabGroup) is { Length: > 0 } id ? long.Parse(id, CultureInfo.InvariantCulture) : null;

    private static string? ProblemWith(FormValues values) =>
        values.Number(Position) is { } position && (position is < 0 or > int.MaxValue || !double.IsInteger(position))
            ? "Enter the default position as a whole number."
            : values.Choice(Visibility) == LabGroupOnly && ChosenGroup(values) is null ? "Choose a lab group."
            : null;

    private async Task<EditForm> FormAsync(MetadataColumnTemplateDto? template, CancellationToken cancellationToken)
    {
        var groups = await source.ReadAsync(
            (context, _) => LabGroupOptions.LoadAsync(context, template?.LabGroup is { } current ? [current] : [], cancellationToken),
            cancellationToken).ConfigureAwait(false);
        var type = template?.ColumnType ?? ColumnTypes[0];
        var visibility = template?.Visibility ?? "private";
        RowList<string> visibilities = ["private", LabGroupOnly, "public"];
        return new EditForm
        {
            Title = template is null ? "New Template" : "Edit Template",
            SubmitLabel = template is null ? "Create" : "Save",
            Fields =
            [
                new TextField(Name, "Name", template?.Name ?? "") { IsRequired = true },
                new TextField(Description, "Description (optional)", template?.Description ?? "") { IsMultiline = true },
                new TextField(Category, "Category (optional)", template?.Category ?? ""),
                new TextField(Tags, "Tags (separated by commas)", string.Join(", ", template?.Tags ?? [])),
                new TextField(Column, "Column name (SDRF)", template?.ColumnName ?? "") { IsRequired = true },
                new ChoiceField(Type, "Type", TypeOptions(type), type) { IsRequired = true },
                new NumberField(Position, "Default position (optional)", template?.DefaultPosition),
                new TextField(Ontology, "Ontology type (optional)", template?.OntologyType ?? ""),
                new TextField(Default, "Default value (optional)", template?.DefaultValue ?? "") { SearchWith = SearchTerms },
                new SwitchField(Typeahead, "Suggest values while typing", template?.EnableTypeahead ?? true),
                new SwitchField(NotAvailable, "Not available by default", template?.NotAvailable ?? false),
                new SwitchField(Excel, "Dropdown in Excel files", template?.ExcelValidation ?? true),
                new ChoiceField(
                    Visibility,
                    "Visibility",
                    [
                        .. (visibilities.Contains(visibility) ? visibilities : visibilities.Append(visibility))
                            .Select(option => new FormOption(option, ColumnTemplateRows.VisibilityOf(option))),
                    ],
                    visibility) { IsRequired = true },
                new ChoiceField(LabGroup, "Lab group", groups, template?.LabGroup?.ToString(CultureInfo.InvariantCulture))
                {
                    EmptyMessage = LabGroupOptions.None, ShownWhen = Visibility, ShownFor = [LabGroupOnly],
                },
            ],
            Check = ProblemWith,
            Submit = (values, token) => ChangeAsync(
                (connection, running) => template is null
                    ? connection.PostAsync<CreateColumnTemplateRequest, MetadataColumnTemplateDto>(Path, RequestFrom(values), running)
                    : connection.PatchAsync<CreateColumnTemplateRequest, MetadataColumnTemplateDto>($"{Path}{template.Id}/", RequestFrom(values), running),
                token),
        };
    }

    private async Task<IReadOnlyList<SuggestedText>> SearchTerms(FormValues values, string search, CancellationToken cancellationToken)
    {
        var type = values.Text(Ontology);
        if (type.Length == 0 || search.Trim().Length < OntologyTerms.MinimumSearch)
        {
            return [];
        }

        IReadOnlyList<OntologySuggestionDto> found = [];
        await source.OnServerAsync(
            async (connection, _, running) => found = await OntologyTerms.SuggestAsync(connection, type, search.Trim(), running).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
        return [.. found.Select(term => new SuggestedText(term.Value, term.DisplayName, term.Description ?? ""))];
    }

    private async Task<MetadataColumnTemplateDto> ReadAsync(long id, CancellationToken cancellationToken)
    {
        MetadataColumnTemplateDto? template = null;
        await source.OnServerAsync(
            async (connection, _, running) => template = await connection.GetAsync<MetadataColumnTemplateDto>($"{Path}{id}/", running).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
        return template!;
    }

    private async Task<EditResult> ChangeAsync(Func<SyncConnection, CancellationToken, Task> change, CancellationToken cancellationToken)
    {
        await source.OnServerAsync((connection, _, running) => change(connection, running), cancellationToken).ConfigureAwait(false);
        source.ColumnTemplateChanges++;
        return new EditResult { Refreshes = true };
    }
}

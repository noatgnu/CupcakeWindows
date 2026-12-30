using System.Text.Json;
using System.Text.Json.Nodes;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Networking.Instruments;
using Cupcake.Core.Networking.Json;
using Cupcake.Core.Networking.Metadata;
using Xunit;

namespace Cupcake.Core.Tests.Networking;

public sealed class DtoTests
{
    private const string Column = """
        {"id": 1, "name": "characteristics[organism]", "type": "characteristics", "not_applicable": false, "not_available": false,
         "mandatory": true, "hidden": false, "readonly": false, "staff_only": false, "modifiers": null,
         "ontology_options": ["species", 2], "possible_default_values": ["a", 1, {"b": 2}], "units": "kg",
         "validators": [{"type": "ontology"}], "custom_validation_rules": {}}
        """;

    private static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json, ApiJson.Options)!;

    private static string Write<T>(T value) => JsonSerializer.Serialize(value, ApiJson.Options);

    [Fact]
    public void EveryDtoHasAUsableJsonContract()
    {
        var types = typeof(ProjectDto).Assembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false, IsPublic: true }
                && type.Namespace == typeof(ProjectDto).Namespace)
            .ToList();

        Assert.True(types.Count > 200);
        Assert.All(types, type => Assert.NotNull(ApiJson.Options.GetTypeInfo(type)));
    }

    [Fact]
    public void ReadsColumnsLeniently()
    {
        var column = Read<MetadataColumnDto>(Column);

        Assert.Empty(column.OntologyOptions);
        Assert.Equal(["a"], column.PossibleDefaultValues);
        Assert.Empty(column.Units);
        Assert.Equal("""[{"type":"ontology"}]""", column.ValidatorsJson);
        Assert.Null(column.CustomValidationRulesJson);
        Assert.Empty(column.Modifiers);
    }

    [Fact]
    public void NullsFallBackToTheirDefaults()
    {
        var template = Read<MetadataColumnTemplateDto>("""
            {"id": 1, "name": "n", "column_name": "c", "column_type": "t", "is_system_template": false, "visibility": "private",
             "can_edit": true, "can_delete": true, "enable_typeahead": null, "tags": null}
            """);
        Assert.True(template.EnableTypeahead);
        Assert.True(template.ExcelValidation);
        Assert.Empty(template.Tags);

        var notification = Read<SystemNotificationDto>("""
            {"id": "n1", "notification_type": null, "related_object_type": "storedreagent", "object_id": 7}
            """);
        Assert.Equal("system", notification.NotificationType);
        Assert.Equal(new SystemNotificationTarget.StoredReagent(7), notification.Target);
    }

    [Fact]
    public void MissingOrNullRequiredValuesAreRejected()
    {
        Assert.Throws<JsonException>(() => Read<ProjectDto>("""{"id": 1}"""));
        Assert.Throws<JsonException>(() => Read<ProjectDto>("""{"id": 1, "project_name": null}"""));
    }

    [Fact]
    public void OnlyRequestsThatClearValuesSendNull()
    {
        Assert.Equal("""{"funder":null,"cost_center":"CC"}""", Write(new UpdateInstrumentJobFunderCostCenterRequest { CostCenter = "CC" }));
        Assert.Equal("""{"project":null}""", Write(new UpdateInstrumentJobProjectRequest()));
        Assert.Equal("""{"project_name":"A"}""", Write(new CreateProjectRequest { ProjectName = "A" }));

        var reagent = JsonNode.Parse(Write(new UpdateStoredReagentRequest
        {
            Shareable = true, AccessAll = false, AccessUsers = [], AccessLabGroups = [], NotifyOnLowStock = false,
        }))!.AsObject();
        Assert.False(reagent.ContainsKey("storage_object"));
        Assert.True(reagent.ContainsKey("barcode"));
    }

    [Fact]
    public void UsesTheServersNamesForRenamedFields()
    {
        Assert.Equal("""{"user_id":3}""", Write(new AddLabGroupMemberRequest { UserId = 3 }));
        Assert.Contains("\"protocol\":4", Write(new RateProtocolRequest { Protocol = 4, ComplexityRating = 1, DurationRating = 2 }), StringComparison.Ordinal);
        Assert.Equal(9, Read<AsyncTaskDto>("""{"id": "t", "task_type": "E", "status": "SUCCESS", "metadata_table": 9}""").TableId);
        Assert.Equal(
            """{"template_samples":[1],"target_sample_count":4,"variations":[{"column_id":7,"type":"range","start":1,"end":4,"step":1}],"fill_strategy":"cartesian_product"}""",
            Write(new AdvancedAutofillRequest
            {
                TemplateSamples = [1],
                TargetSampleCount = 4,
                Variations = [AutofillVariationSpec.Range(7, 1, 4)],
                FillStrategy = AutofillFillStrategy.CartesianProduct,
            }));
    }

    [Fact]
    public void ReadsOntologyDetailsForTheMatchingVocabulary()
    {
        var suggestion = Read<OntologySuggestionDto>("""
            {"id": "9606", "value": "homo sapiens", "display_name": "Human", "ontology_type": "ncbi_taxonomy",
             "full_data": {"tax_id": 9606, "scientific_name": "Homo sapiens", "synonyms": null}}
            """);

        Assert.Equal(9606, suggestion.TaxonomyFullData?.TaxId);
        Assert.Null(Read<OntologySuggestionDto>("""{"id": "1", "value": "a", "display_name": "a", "ontology_type": "x"}""").FullData);
    }

    [Fact]
    public void ReadsValidationReports()
    {
        var issue = ValidationIssue.Parse(
            "[ms-proteomics] [Row 3, Column 'characteristics[organism]'] Value: \"human\" Term not found (ONTOLOGY_TERM_NOT_FOUND) [ERROR]\n  → Suggestion: Use homo sapiens");
        Assert.Equal(
            ("ms-proteomics", "Row 3, characteristics[organism]", "human", "Term not found", "ONTOLOGY_TERM_NOT_FOUND", "ERROR", "Use homo sapiens"),
            (issue.Schema, issue.Location, issue.Value, issue.Message, issue.Code, issue.Level, issue.Suggestion));

        var task = Read<TableValidationTaskDto>("""
            {"id": "t1", "status": "SUCCESS", "result": {"success": false, "summary": {"failed_schemas": 1}, "errors": ["ignored"],
             "schema_results": [{"schema_name": "ms", "success": false, "errors": ["[Column 'assay name'] Required column missing"]}]}}
            """);
        var report = TableValidationReport.From(task.Result)!;
        Assert.True(task.IsFinished);
        Assert.Equal((1, 1), (report.ErrorCount, report.FailedSchemas));
        Assert.Equal("assay name", report.Schemas[0].Errors[0].Column);
        Assert.Null(Read<TableValidationTaskDto>("""{"id": "t2", "status": "STARTED", "result": "queued"}""").Result);
    }

    [Fact]
    public void ATableColumnTakesOnlyTheLatestFileColumn()
    {
        var mapping = new ColumnOverrideMapping(Read<ColumnOverrideSuggestion>("""
            {"fileHeaders": [{"fileColIndex": 0, "header": "a"}, {"fileColIndex": 1, "header": "b"}],
             "tableColumns": [{"columnId": 5, "columnName": "a", "columnPosition": 0}],
             "suggestedMapping": [{"fileColIndex": 0, "columnId": 5}, {"fileColIndex": 1, "columnId": null}]}
            """));

        Assert.Equal("""[{"fileColIndex":0,"columnId":5},{"fileColIndex":1,"columnId":null}]""", mapping.WireJson());
        Assert.Equal("""[{"fileColIndex":1,"columnId":5}]""", mapping.With(1, new ColumnOverrideChoice.Existing(5)).WireJson());
    }

    [Fact]
    public void ChecksSupportInformationBeforeSaving()
    {
        var draft = new SupportInformationDraft { VendorName = " Thermo ", MaintenanceFrequencyDays = "90" };
        Assert.True(draft.CanSave);
        Assert.Equal("Thermo", (string?)draft.ToJson()["vendor_name"]);
        Assert.True(draft.ToJson().ContainsKey("serial_number"));
        Assert.Null(draft.ToJson()["serial_number"]);
        Assert.False(new SupportInformationDraft().CanSave);
        Assert.NotNull((draft with { MaintenanceFrequencyDays = "0" }).FrequencyError);
        Assert.Equal("Use YYYY-MM-DD", (draft with { WarrantyEndDate = "31/12/2027" }).DateError);
        Assert.NotNull((draft with { WarrantyStartDate = "2027-01-01", WarrantyEndDate = "2026-01-01" }).DateError);
    }

    [Theory]
    [InlineData(null, WarrantyState.None)]
    [InlineData("2026-12-28", WarrantyState.Expired)]
    [InlineData("2027-01-15", WarrantyState.EndingSoon)]
    [InlineData("2027-12-31", WarrantyState.Active)]
    public void WarrantyFollowsTheEndDate(string? endDate, WarrantyState expected)
    {
        Assert.Equal(expected, Warranty.StateOn(new DateOnly(2026, 12, 29), endDate));
    }
}

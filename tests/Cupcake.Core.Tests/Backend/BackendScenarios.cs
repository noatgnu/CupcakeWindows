using System.Net;
using System.Text;
using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Networking.Metadata;
using Xunit;

namespace Cupcake.Core.Tests.Backend;

public static class BackendScenarios
{
    public const string ProtocolsIo = "protocolsio";

    public static IReadOnlyDictionary<string, Func<BackendContext, Task>> All { get; } =
        new Dictionary<string, Func<BackendContext, Task>>
        {
            ["sync"] = SyncScenario.RunAsync,
            ["account"] = AccountAsync,
            ["notebook"] = NotebookAsync,
            ["inventory"] = InventoryAsync,
            ["instruments"] = InstrumentsAsync,
            ["metadata"] = MetadataAsync,
            ["records"] = RecordScenario.RunAsync,
            ["edits"] = EditScenario.RunAsync,
            ["overrides"] = EditScenario.RunOverridesAsync,
            ["favourites"] = EditScenario.RunFavouritesAsync,
            ["history"] = EditScenario.RunHistoryAsync,
            ["templates"] = EditScenario.RunTemplatesAsync,
            ["schemas"] = EditScenario.RunSchemasAsync,
            ["tables"] = EditScenario.RunTablesAsync,
            ["labgroups"] = EditScenario.RunLabGroupsAsync,
            ["conflicts"] = EditScenario.RunConflictsAsync,
            [ProtocolsIo] = EditScenario.RunProtocolsIoAsync,
        };

    private static async Task AccountAsync(BackendContext backend)
    {
        var rejected = await Assert.ThrowsAsync<ApiHttpException>(
            () => backend.Auth.LoginAsync(BackendContext.Username, "wrong", backend.CancellationToken));
        Assert.Equal(HttpStatusCode.Unauthorized, rejected.StatusCode);
        Assert.Equal("Invalid credentials", rejected.UserFacingMessage);

        var login = await backend.Auth.LoginAsync(BackendContext.Username, BackendContext.Password, backend.CancellationToken);
        Assert.Equal(BackendContext.Username, login.User.Username);
        var refreshed = await backend.Auth.RefreshAsync(login.RefreshToken, backend.CancellationToken);
        Assert.NotEmpty(refreshed.Access);
        var reused = await Assert.ThrowsAsync<ApiHttpException>(
            () => backend.Auth.RefreshAsync(login.RefreshToken, backend.CancellationToken));
        Assert.Equal(HttpStatusCode.Unauthorized, reused.StatusCode);

        var token = await backend.SignInAsync();
        Assert.Equal("write", token.Permission);
        var profile = await backend.GetAsync<UserProfileDto>($"users/{token.User}/");
        Assert.True(profile.IsStaff);
        Assert.Contains((await backend.ListAsync<UserDto>("users/")).Results, user => user.Username == "colleague");
        Assert.NotEmpty((await backend.ListAsync<VocabularyDto>("vocabularies/")).Results);
        Assert.Equal(
            BackupCrossAccountReplayPolicy.Blocked,
            (await backend.GetAsync<PublicSiteConfigReplayDto>("site-config/public/")).Policy);
        Assert.NotNull(await backend.ListAsync<SystemNotificationDto>("notifications/"));

        var group = await backend.PostAsync<CreateLabGroupRequest, LabGroupDto>(
            "lab-groups/",
            new CreateLabGroupRequest { Name = "Proteomics", AllowMemberInvites = true, AllowProcessJobs = true });
        Assert.Equal("Proteomics", group.Name);
        var invitation = await backend.PostAsync<CreateLabGroupInvitationRequest, LabGroupInvitationDto>(
            $"lab-groups/{group.Id}/invite_user/",
            new CreateLabGroupInvitationRequest { InvitedEmail = "colleague@example.org" });
        Assert.Equal("pending", invitation.Status);

        await backend.Auth.RevokeDeviceTokenAsync(token.Token, backend.CancellationToken);
        var revoked = await Assert.ThrowsAsync<ApiHttpException>(() => backend.ListAsync<ProjectDto>("projects/"));
        Assert.Contains(revoked.StatusCode, new[] { HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden });
    }

    private static async Task NotebookAsync(BackendContext backend)
    {
        await backend.SignInAsync();
        var project = await backend.PostAsync<CreateProjectRequest, ProjectDto>(
            "projects/", new CreateProjectRequest { ProjectName = "Rab10", ProjectDescription = "Phosphorylation – α" });
        Assert.Equal("Phosphorylation – α", project.ProjectDescription);

        var protocol = await backend.PostAsync<CreateProtocolRequest, ProtocolDto>(
            "protocols/", new CreateProtocolRequest { ProtocolTitle = "Sample prep", Enabled = true });
        Assert.Empty(protocol.Sections);
        var section = await backend.PostAsync<CreateProtocolSectionRequest, SavedProtocolSectionDto>(
            "sections/", new CreateProtocolSectionRequest { Protocol = protocol.Id, SectionDescription = "Setup", Order = 0 });
        var step = await backend.PostAsync<CreateProtocolStepRequest, ProtocolStepDto>(
            "steps/",
            new CreateProtocolStepRequest { Protocol = protocol.Id, StepSection = section.Id, StepDescription = "Label tubes", StepDuration = 60, Order = 0 });
        var complete = await backend.GetAsync<ProtocolDto>($"protocols/{protocol.Id}/");
        Assert.Equal("Label tubes", Assert.Single(Assert.Single(complete.Sections).Steps).StepDescription);

        var session = await backend.PostAsync<CreateSessionRequest, SessionDto>(
            "sessions/", new CreateSessionRequest { Name = "Run 1", Enabled = true, Protocols = [protocol.Id], Projects = [project.Id] });
        Assert.Equal([protocol.Id], session.Protocols);
        var note = await backend.PostAsync<CreateStepAnnotationRequest, StepAnnotationDto>(
            "step-annotations/",
            new CreateStepAnnotationRequest
            {
                Session = session.Id,
                Step = step.Id,
                AnnotationData = new AnnotationDataRequest { Annotation = "Gloves are on." },
            });
        Assert.Equal("Gloves are on.", note.AnnotationText);
        var sessionNote = await backend.PostAsync<CreateSessionTextAnnotationRequest, SessionAnnotationDto>(
            "session-annotations/",
            new CreateSessionTextAnnotationRequest
            {
                Session = session.Id,
                Order = 0,
                AnnotationData = new CreateSessionTextAnnotationRequest.TextAnnotationData
                {
                    Annotation = "Started late",
                    AnnotationType = "text",
                    AutoTranscribe = false,
                },
            });
        Assert.Equal("Started late", sessionNote.AnnotationText);
        var timer = await backend.PostAsync<CreateTimeKeeperRequest, TimeKeeperDto>(
            "time-keepers/",
            new CreateTimeKeeperRequest { Session = session.Id, Step = step.Id, CurrentDuration = 60, OriginalDuration = 60 });
        Assert.True((await backend.PostAsync<object, TimeKeeperActionResponse>($"time-keepers/{timer.Id}/start_timer/", new { })).TimeKeeper.Started);

        Assert.NotEmpty((await backend.ListAsync<ProjectDto>("projects/")).Results);
        Assert.NotEmpty((await backend.ListAsync<SessionDto>("sessions/")).Results);
        Assert.NotEmpty((await backend.ListAsync<StepAnnotationDto>("step-annotations/")).Results);

        var invalid = await Assert.ThrowsAsync<ApiHttpException>(() => backend.PostAsync<object, ProjectDto>("projects/", new { }));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.StartsWith("project_name: ", invalid.UserFacingMessage, StringComparison.Ordinal);
    }

    private static async Task InventoryAsync(BackendContext backend)
    {
        await backend.SignInAsync();
        var freezer = await backend.PostAsync<CreateStorageObjectRequest, StorageObjectDto>(
            "storage-objects/", new CreateStorageObjectRequest { ObjectName = "Freezer A", ObjectType = "freezer" });
        Assert.Null(freezer.StoredAt);
        var reagent = await backend.PostAsync<CreateReagentRequest, ReagentDto>(
            "reagents/", new CreateReagentRequest { Name = "NaCl", Unit = "g" });
        var stored = await backend.PostAsync<CreateStoredReagentRequest, StoredReagentDto>(
            "stored-reagents/",
            new CreateStoredReagentRequest
            {
                Reagent = reagent.Id,
                StorageObject = freezer.Id,
                Quantity = 100.5,
                Barcode = "ABC-1",
                ExpirationDate = "2027-06-30",
            });
        Assert.Equal(100.5, stored.Quantity);
        var action = await backend.PostAsync<CreateReagentActionRequest, ReagentActionDto>(
            "reagent-actions/",
            new CreateReagentActionRequest { Reagent = stored.Id, ActionType = "reserve", Quantity = 12.25 });
        Assert.Equal("reserve", action.ActionType);
        Assert.Equal(88.25, (await backend.GetAsync<StoredReagentDto>($"stored-reagents/{stored.Id}/")).CurrentQuantity);
        var cleared = await backend.PatchAsync<UpdateStoredReagentRequest, StoredReagentDto>(
            $"stored-reagents/{stored.Id}/",
            new UpdateStoredReagentRequest
            {
                Shareable = true,
                AccessAll = false,
                AccessUsers = [],
                AccessLabGroups = [],
                NotifyOnLowStock = false,
            });
        Assert.Null(cleared.ExpirationDate);
        Assert.True(string.IsNullOrEmpty(cleared.Barcode));
        Assert.NotEmpty((await backend.ListAsync<StoredReagentDto>("stored-reagents/")).Results);
        await backend.DeleteAsync($"reagent-actions/{action.Id}/");
    }

    private static async Task InstrumentsAsync(BackendContext backend)
    {
        await backend.SignInAsync();
        var instrument = await backend.PostAsync<CreateInstrumentRequest, InstrumentDto>(
            "instruments/",
            new CreateInstrumentRequest { InstrumentName = "Orbitrap", Enabled = true, AcceptsBookings = true, AllowOverlappingBookings = false });
        var booking = new CreateInstrumentUsageRequest
        {
            Instrument = instrument.Id,
            TimeStarted = "2027-01-04T09:00:00Z",
            TimeEnded = "2027-01-04T11:30:00Z",
            Description = "HEp-3 run",
            Maintenance = false,
        };
        var usage = await backend.PostAsync<CreateInstrumentUsageRequest, InstrumentUsageDto>("instrument-usage/", booking);
        Assert.Equal("2.50", usage.UsageHours);
        var overlap = await Assert.ThrowsAsync<ApiHttpException>(
            () => backend.PostAsync<CreateInstrumentUsageRequest, InstrumentUsageDto>("instrument-usage/", booking));
        Assert.Contains("overlapping", overlap.UserFacingMessage, StringComparison.OrdinalIgnoreCase);
        var log = await backend.PostAsync<CreateMaintenanceLogRequest, MaintenanceLogDto>(
            "maintenance-logs/",
            new CreateMaintenanceLogRequest
            {
                Instrument = instrument.Id,
                MaintenanceDate = "2027-01-05T09:00:00Z",
                MaintenanceType = "routine",
                Status = "pending",
                MaintenanceDescription = "Source clean",
            });
        Assert.Equal("routine", log.MaintenanceType);

        var job = await backend.PostAsync<CreateInstrumentJobRequest, InstrumentJobDto>(
            "instrument-jobs/", new CreateInstrumentJobRequest { JobName = "HEp-3 follow-up" });
        await backend.PatchAsync<UpdateInstrumentJobFunderCostCenterRequest, InstrumentJobDto>(
            $"instrument-jobs/{job.Id}/", new UpdateInstrumentJobFunderCostCenterRequest { Funder = "Wellcome", CostCenter = "CC-1" });
        var updated = await backend.GetAsync<InstrumentJobDto>($"instrument-jobs/{job.Id}/");
        Assert.Equal("Wellcome", updated.Funder);
        Assert.Equal("HEp-3 follow-up", (await backend.GetAsync<InstrumentJobDetailsDto>($"instrument-jobs/{job.Id}/")).JobName);
        Assert.Contains("Wellcome", (await backend.GetAsync<JobAutocompleteFields>("instrument-jobs/autocomplete_fields/")).Funders);

        var availability = await backend.PostAsync<object, ResourceAvailabilityResponse>(
            "resource-availability/",
            new { items = new[] { new { type = "instrument", id = instrument.Id }, new { type = "instrument", id = 999999L } } });
        Assert.Equal(2, availability.Results.Count);
        Assert.True(availability.Results[0].IsAvailable);
        Assert.False(availability.Results[1].IsAvailable);
    }

    private static async Task MetadataAsync(BackendContext backend)
    {
        await backend.SignInAsync();
        var table = await backend.PostAsync<object, MetadataTableDto>("metadata-tables/", new { name = "HEp-3 samples", sample_count = 2 });
        var added = await backend.PostAsync<AddColumnWithAutoReorderRequest, AddColumnWithAutoReorderResponse>(
            $"metadata-tables/{table.Id}/add_column_with_auto_reorder/",
            new AddColumnWithAutoReorderRequest
            {
                ColumnData = new AddColumnDataRequest { Name = "characteristics[organism]", Type = "characteristics", Value = "homo sapiens" },
            });
        Assert.Equal("characteristics[organism]", added.Column.Name);
        var changed = await backend.PostAsync<UpdateColumnValueRequest, UpdateColumnValueResponse>(
            $"metadata-columns/{added.Column.Id}/update_column_value/",
            new UpdateColumnValueRequest { Value = "mus musculus", SampleIndices = [2], ValueType = ColumnValueUpdateType.SampleSpecific });
        Assert.Equal("mus musculus", Assert.Single(changed.Column.Modifiers).Value);
        var replaced = await backend.PostAsync<ReplaceColumnValueRequest, ReplaceColumnValueResponse>(
            $"metadata-columns/{added.Column.Id}/replace_value/",
            new ReplaceColumnValueRequest { OldValue = "mus musculus", NewValue = "rattus norvegicus", UpdatePools = false });
        Assert.Equal("rattus norvegicus", replaced.NewValue);

        var file = Encoding.UTF8.GetBytes("characteristics[organism]\tcomment[instrument]\nbos taurus\tOrbitrap\nbos taurus\tOrbitrap\n");
        var suggestion = await backend.UploadAsync<ColumnOverrideSuggestion>(
            $"metadata-tables/{table.Id}/suggest_column_mapping/",
            new MultipartForm().AddFile("file", "samples \"α\".tsv", "text/tab-separated-values", file).AddField("algorithm", "name"));
        var mapping = new ColumnOverrideMapping(suggestion);
        Assert.Equal(2, mapping.MappedCount);
        Assert.Equal(1, mapping.NewColumnCount);
        MultipartForm OverrideForm() => new MultipartForm()
            .AddFile("file", "samples.tsv", "text/tab-separated-values", file)
            .AddField("column_mapping", mapping.WireJson())
            .AddField("update_value", "true")
            .AddField("update_modifiers", "true")
            .AddField("normalize_ontology", "false");
        var preview = await backend.UploadAsync<ColumnOverridePreview>($"metadata-tables/{table.Id}/preview_column_override/", OverrideForm());
        Assert.Equal("bos taurus", Assert.Single(preview.ColumnsMatched).NewValue);
        Assert.Equal("comment[instrument]", Assert.Single(preview.ColumnsToAdd).FileHeader);
        var committed = await backend.UploadAsync<ColumnOverrideCommitResult>($"metadata-tables/{table.Id}/commit_column_override/", OverrideForm());
        Assert.Equal(1, committed.ColumnsUpdated);
        Assert.Equal(1, committed.ColumnsAdded);

        var pool = await backend.PostAsync<CreateSamplePoolRequest, SamplePoolDto>(
            "sample-pools/",
            new CreateSamplePoolRequest
            {
                MetadataTable = table.Id,
                PoolName = "Pool 1",
                PooledOnlySamples = [1, 2],
                PooledAndIndependentSamples = [],
                IsReference = false,
            });
        Assert.Equal([1, 2], pool.PooledOnlySamples);
        var template = await backend.PostAsync<CreateColumnTemplateRequest, MetadataColumnTemplateDto>(
            "column-templates/",
            new CreateColumnTemplateRequest
            {
                Name = "Sex",
                ColumnName = "characteristics[sex]",
                ColumnType = "characteristics",
                Visibility = "private",
            });
        Assert.Equal("private", template.Visibility);
        var tableTemplate = await backend.PostAsync<CreateMetadataTableTemplateRequest, MetadataTableTemplateDto>(
            "metadata-table-templates/", new CreateMetadataTableTemplateRequest { Name = "Lab default", Visibility = "private" });
        Assert.Equal("Lab default", tableTemplate.Name);
        Assert.Contains(
            (await backend.GetAsync<MetadataTableDto>($"metadata-tables/{table.Id}/")).Columns,
            column => column.Name == "comment[instrument]");
    }
}

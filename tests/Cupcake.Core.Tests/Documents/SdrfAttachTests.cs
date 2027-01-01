using System.Net;
using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Cupcake.Core.Metadata.Documents;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Storage;
using Cupcake.Core.Sync;
using Cupcake.Core.Tests.Browsing;
using Cupcake.Core.Tests.Sync;
using Xunit;

namespace Cupcake.Core.Tests.Documents;

public sealed class SdrfAttachTests : IDisposable
{
    private const string Import = "POST metadata-management/import_sdrf_file/";
    private readonly string directory = Directory.CreateTempSubdirectory("cupcake-tests-").FullName;
    private readonly CachedInstrumentJob job = new() { ServerId = 30, JobName = "Run", MetadataTableServerId = 300 };
    private readonly SyncHarness harness;
    private readonly SdrfDocuments documents;
    private readonly SdrfAttachments attachments;
    private readonly BrowseSource source;
    private readonly SdrfLibrary library;

    public SdrfAttachTests()
    {
        documents = new SdrfDocuments(directory);
        harness = new SyncHarness(change => attachments!.FollowAsync(change));
        attachments = new SdrfAttachments(documents, harness.Sync);
        source = new BrowseSource(harness.Notebook, harness.Sync, () => false, new FixedClock(DateTimeOffset.UnixEpoch), documents: documents);
        library = new SdrfLibrary(documents, new ViewPreferences(Path.Combine(directory, "preferences.json")), () => source);
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        harness.Dispose();
        Directory.Delete(directory, recursive: true);
    }

    [Fact]
    public async Task ANewJobIsCreatedAndGetsTheDocument()
    {
        var document = documents.CreateBlank("Offline Table", 3);
        var result = await AttachAsync(document, ("name", "Offline Job"));
        Assert.True(result.SendsChanges);
        var waiting = Assert.IsType<SdrfAttachment.Waiting>(documents.Find(document.Id)!.Attachment);
        Assert.Equal("Offline Job", waiting.JobName);
        var page = await RecordPage.For(source, new RecordLink.Job(waiting.JobClientId)).LoadAsync([], Cancellation);
        var section = Assert.Single(page!.Sections, section => section.Title == "Metadata Table");
        Assert.Contains(new FieldItem("Status", "Waiting to attach", BadgeTone.Caution), section.Items);
        Assert.Equal(new RecordEdit.OpenSdrfDocument(document.Id), Assert.Single(section.Edits).Edit);

        harness.On("POST instrument-jobs/", Job("null"), HttpStatusCode.Created)
            .On("GET instrument-jobs/30/", Job("null"))
            .On("POST metadata-tables/", Table(), HttpStatusCode.Created)
            .On("PATCH instrument-jobs/30/", Job("300"))
            .On("GET metadata-tables/300/", Table())
            .On(Import, """{"message": "ok"}""");
        await harness.Sync.ReplayOutboxAsync();

        Assert.Empty(await harness.EntriesAsync());
        Assert.Equal(new SdrfAttachment.Attached(waiting.JobClientId, "Run", 30, 300), documents.Find(document.Id)!.Attachment);
        Assert.Equal(300, (await harness.RowAsync<CachedInstrumentJob>(waiting.JobClientId)).MetadataTableServerId);
        Assert.Contains("sample 3", Assert.Single(harness.Requests, request => request.Route == Import).Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditsBeforeTheUploadAreInItAndEditsDuringItFollow()
    {
        await harness.SaveAsync(job);
        var document = documents.CreateBlank("Race", 2);
        await attachments.AttachAsync(document.Id, job.ClientId, Cancellation);
        var editor = library.Edit(document.Id);
        await SetOrganismAsync(1, "Homo sapiens");
        await SetOrganismAsync(2, "Homo sapiens");

        harness.On("GET metadata-tables/300/", Table(Column(701, "source name", staffOnly: false), Column(703, "characteristics[organism]", staffOnly: true), Column(702, "characteristics[organism]", staffOnly: false)))
            .On(Import, (_, _) =>
            {
                documents.Edit(document.Id, current => current with
                {
                    Columns = [.. current.Columns.Select(column => column.Id == 2 ? column.WithValues(["Homo sapiens", "Mus musculus"]) : column)],
                });
                return StubHandler.Json("""{"message": "ok"}""");
            });
        await harness.Sync.ReplayOutboxAsync();

        Assert.Contains("Homo sapiens", Assert.Single(harness.Requests, request => request.Route == Import).Body, StringComparison.Ordinal);
        var payload = OutboxPayload.Read<BulkUpdateMetadataColumnValuesPayload>(Assert.Single(await harness.EntriesAsync()));
        Assert.Equal((702, 300), (payload.ColumnServerId, payload.TableServerId));
        Assert.Equal([new SampleValue(2, "Mus musculus")], payload.Updates);
        Assert.IsType<SdrfAttachment.Attached>(documents.Find(document.Id)!.Attachment);

        async Task SetOrganismAsync(int sample, string value)
        {
            var form = await editor.OpenAsync(new RecordEdit.EditSampleValues(2, sample), Cancellation);
            var values = form.CreateValues();
            values["value"] = value;
            await form.SubmitAsync(values, Cancellation);
        }
    }

    [Fact]
    public async Task AColumnAddedDuringTheUploadUploadsTheDocumentAgain()
    {
        await harness.SaveAsync(job);
        var document = documents.CreateBlank("Structure", 2);
        await attachments.AttachAsync(document.Id, job.ClientId, Cancellation);
        var uploads = 0;
        harness.On("GET metadata-tables/300/", Table()).On(Import, (_, _) =>
        {
            if (uploads++ == 0)
            {
                documents.Edit(document.Id, current => current with { Columns = [.. current.Columns, current.Columns[1] with { Id = 9, Name = "characteristics[disease]" }] });
            }

            return StubHandler.Json("""{"message": "ok"}""");
        });

        await harness.Sync.ReplayOutboxAsync();

        var imports = harness.Requests.Where(request => request.Route == Import).ToList();
        Assert.Equal([false, true], imports.Select(request => request.Body.Contains("characteristics[disease]", StringComparison.Ordinal)));
        Assert.NotEqual(imports[0].IdempotencyKey, imports[1].IdempotencyKey);
        Assert.Empty(await harness.EntriesAsync());
        Assert.IsType<SdrfAttachment.Attached>(documents.Find(document.Id)!.Attachment);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task ARefusedUploadLetsTheDocumentGo(HttpStatusCode answer)
    {
        await harness.SaveAsync(job);
        var document = documents.CreateBlank("Refused", 2);
        await attachments.AttachAsync(document.Id, job.ClientId, Cancellation);
        harness.On(Import, """{"error": "No."}""", answer);

        await harness.Sync.ReplayOutboxAsync();

        var entry = Assert.Single(await harness.EntriesAsync());
        Assert.Equal(OutboxEntryStatus.Rejected, entry.Status);
        Assert.Null(documents.Find(document.Id)!.Attachment);
        await harness.Sync.Changes.RetryAsync(entry.Id, Cancellation);
        Assert.Equal(new SdrfAttachment.Waiting(job.ClientId, "Run", entry.Id), documents.Find(document.Id)!.Attachment);
        await harness.Sync.Changes.DiscardAsync(entry.Id, Cancellation);
        Assert.Null(documents.Find(document.Id)!.Attachment);
    }

    [Fact]
    public async Task ABusyServerKeepsTheDocumentWaiting()
    {
        await harness.SaveAsync(job);
        var document = documents.CreateBlank("Busy", 2);
        await attachments.AttachAsync(document.Id, job.ClientId, Cancellation);
        harness.On(Import, """{"detail": "busy"}""", HttpStatusCode.ServiceUnavailable);

        await harness.Sync.ReplayOutboxAsync();

        Assert.Equal(OutboxEntryStatus.Pending, Assert.Single(await harness.EntriesAsync()).Status);
        Assert.IsType<SdrfAttachment.Waiting>(documents.Find(document.Id)!.Attachment);
    }

    [Fact]
    public async Task OnlyOneDocumentWaitsForAJobAndADocumentWaitsForOneJob()
    {
        var other = new CachedInstrumentJob { ServerId = 31, JobName = "Other", MetadataTableServerId = 310 };
        await harness.SaveAsync(job, other);
        var first = documents.CreateBlank("First", 2);
        var second = documents.CreateBlank("Second", 2);
        await attachments.AttachAsync(first.Id, job.ClientId, Cancellation);
        await attachments.AttachAsync(second.Id, job.ClientId, Cancellation);

        Assert.Null(documents.Find(first.Id)!.Attachment);
        Assert.Equal(second.Id, documents.WaitingFor(job.ClientId)!.Id);
        Assert.Equal(second.Id.ToString(), (await PayloadAsync()).DocumentId);

        await attachments.AttachAsync(second.Id, other.ClientId, Cancellation);
        Assert.Equal(other.ClientId, (await PayloadAsync()).JobClientId);
        Assert.Null(documents.WaitingFor(job.ClientId));

        await library.OpenAsync(new RecordEdit.DeleteSdrfDocument(second.Id), Cancellation)
            .ContinueWith(form => form.Result.SubmitAsync(form.Result.CreateValues(), Cancellation), Cancellation, TaskContinuationOptions.None, TaskScheduler.Default)
            .Unwrap();
        Assert.Empty(await harness.EntriesAsync());
        Assert.Null(documents.Find(second.Id));

        async Task<AttachLocalSdrfToJobPayload> PayloadAsync() =>
            OutboxPayload.Read<AttachLocalSdrfToJobPayload>(Assert.Single(await harness.EntriesAsync()));
    }

    [Fact]
    public async Task AJobWithATableIsReplacedOnlyAfterAsking()
    {
        var clean = new CachedInstrumentJob { ServerId = 31, JobName = "Clean" };
        await harness.SaveAsync(job, clean, new CachedMetadataColumn
        {
            ServerId = 1, MetadataTableServerId = 300, Name = "Assay Name", Type = "special", StaffOnly = true, Value = "x",
        });
        var document = documents.CreateBlank("Mine", 2);
        var form = await library.Edit(document.Id).OpenAsync(new RecordEdit.AttachSdrf(), Cancellation);
        var values = form.CreateValues();
        Assert.Equal("Job name is needed.", form.ProblemWith(values));
        values["target"] = "existing";
        Assert.Equal("Choose a job.", form.ProblemWith(values));
        Assert.Equal(
            ["Has metadata table", "No metadata table yet"],
            form.Fields.OfType<ChoiceField>().Last().Options.OrderBy(option => option.Detail).Select(option => option.Detail));
        values["job"] = job.ClientId.ToString();

        var question = await Assert.ThrowsAsync<ConfirmationNeededException>(() => form.SubmitAsync(values, Cancellation));
        Assert.Equal(
            "\"Run\" already has a metadata table. Attaching \"Mine.sdrf.tsv\" replaces its submitter columns and sample rows. Staff-only columns and their values are kept. Values in assay name will not be uploaded because those columns are staff-only on this job.",
            question.Message);
        Assert.Null(documents.Find(document.Id)!.Attachment);
        values.ConfirmedTopic = question.Topic;
        await form.SubmitAsync(values, Cancellation);
        Assert.NotNull(documents.WaitingFor(job.ClientId));

        values["job"] = clean.ClientId.ToString();
        await form.SubmitAsync(values, Cancellation);
        Assert.NotNull(documents.WaitingFor(clean.ClientId));
    }

    private static string Column(long id, string name, bool staffOnly) =>
        $$"""{"id": {{id}}, "name": "{{name}}", "type": "special", "column_position": {{id}}, "value": "", "not_applicable": false, "not_available": false, "mandatory": true, "hidden": false, "readonly": false, "staff_only": {{(staffOnly ? "true" : "false")}}, "modifiers": [], "updated_at": "2026-12-27T12:00:00Z"}""";

    private static string Table(params string[] columns) =>
        $$"""{"id": 300, "name": "T", "sample_count": 2, "version": "1", "is_published": false, "can_edit": true, "columns": [{{string.Join(", ", columns)}}]}""";

    private static string Job(string table) =>
        $$"""{"id": 30, "job_name": "Run", "job_type": "analysis", "status": "draft", "metadata_table": {{table}}}""";

    private async Task<EditResult> AttachAsync(SdrfDocument document, params (string Key, object Value)[] typed)
    {
        var form = await library.Edit(document.Id).OpenAsync(new RecordEdit.AttachSdrf(), Cancellation);
        var values = form.CreateValues();
        foreach (var (key, value) in typed)
        {
            values[key] = value;
        }

        return await form.SubmitAsync(values, Cancellation);
    }
}

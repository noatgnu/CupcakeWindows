using System.Net;
using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Cupcake.Core.Networking;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Cupcake.Core.Tests.Browsing;
using Cupcake.Core.Tests.Sync;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Cupcake.Core.Tests.Editing;

public sealed class ProtocolEditTests : IDisposable
{
    private readonly SyncHarness harness = new();
    private readonly CachedProtocol protocol = new() { ProtocolTitle = "Lysis", Enabled = true, ServerId = 1, OwnerServerId = 1 };
    private readonly CachedProtocolSection section;
    private readonly CachedProtocolStep step;
    private readonly CachedReagent taq = new() { ServerId = 6, Name = "Taq", Unit = "uL" };
    private readonly CachedStepReagent use;

    public ProtocolEditTests()
    {
        section = new CachedProtocolSection { ServerId = 2, Order = 4, SectionDescription = "<b>Setup</b>", ProtocolClientId = protocol.ClientId };
        step = new CachedProtocolStep { ServerId = 3, Order = 7, StepDescription = "<p>Spin</p>", StepDuration = 60, SectionClientId = section.ClientId };
        use = new CachedStepReagent { ServerId = 8, StepClientId = step.ClientId, ReagentClientId = taq.ClientId, Quantity = 2, Scalable = true };
        protocol.Sections.Add(section);
        section.Steps.Add(step);
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private BrowseSource Source => new(harness.Notebook, harness.Sync, () => false, new FixedClock(DateTimeOffset.UnixEpoch));

    private BrowseSource Offline => new(harness.Notebook, null, () => true, new FixedClock(DateTimeOffset.UnixEpoch));

    public void Dispose() => harness.Dispose();

    [Fact]
    public async Task AProtocolIsWrittenFromNothingAndQueuedInOrder()
    {
        await harness.SaveAsync(taq);
        var opened = (await RunAsync(new RecordEdit.NewProtocol(), ("title", "PCR"), ("description", "<p>Hot start</p>"))).Opens!;
        await RunAsync(await FindAsync(opened, "Add Section"), ("name", "Mix"));
        await RunAsync(await FindAsync(opened, "Add Step"), ("description", "<p>Add enzyme</p>"), ("duration", 90));
        await RunAsync(await FindAsync(opened, "Add Step"), ("description", "<p>Vortex</p>"));
        await RunAsync(await FindAsync(opened, "Attach Reagent"), ("reagent", new ReagentName("taq", "uL")), ("quantity", 0.5));
        await RunAsync(
            await FindAsync(opened, "Attach Reagent"),
            ("reagent", new ReagentName("Buffer", "mL")), ("quantity", 1.5), ("scalable", true), ("factor", 3.0));

        var page = await PageAsync(opened);
        Assert.Equal(["Description", "Mix (1m 30s)"], page.Sections.Select(item => item.Title));
        var steps = page.Sections[1].Items.Cast<StepItem>().ToList();
        Assert.Equal(["Add enzyme", "Vortex"], steps.Select(item => item.Text.PlainText));
        Assert.Equal(["Buffer: 1.5 mL (×3 = 4.5 mL)", "Taq: 0.5 uL"], steps[0].Reagents.Select(line => line.Text).Order());
        Assert.Equal(2, await harness.ReadAsync(context => context.Reagents.CountAsync(Cancellation)));
        Assert.Equal(
            [
                OutboxOperationType.CreateProtocol, OutboxOperationType.CreateSection, OutboxOperationType.CreateStep,
                OutboxOperationType.CreateStep, OutboxOperationType.CreateStepReagent, OutboxOperationType.CreateStepReagent,
            ],
            (await harness.EntriesAsync()).Select(entry => entry.OperationType));
    }

    [Fact]
    public async Task ChangesToSavedStepsGoToTheServerFirst()
    {
        await SaveAllAsync();
        harness.On("PATCH steps/3/", """{"id": 3, "step_description": "<p>Mix</p>", "step_duration": null, "order": 7}""");
        harness.On("PATCH sections/2/", """{"id": 2}""");
        harness.On(
            "PATCH step-reagents/8/",
            """{"id": 8, "step": 3, "reagent": {"id": 6, "name": "Taq", "unit": "uL"}, "quantity": 4, "scalable": false, "scalable_factor": 1}""");

        await RunAsync(new RecordEdit.EditStep(step.ClientId), ("description", "<p>Mix</p>"), ("duration", null));
        await RunAsync(new RecordEdit.RenameSection(section.ClientId), ("name", "Prepare"));
        await RunAsync(new RecordEdit.EditStepReagent(use.ClientId), ("quantity", 4.0), ("scalable", false));

        Assert.Contains("\"step_duration\":null", harness.Requests[0].Body, StringComparison.Ordinal);
        Assert.Equal((null, "<p>Mix</p>"), await RowAsync<CachedProtocolStep, (int?, string)>(step.ClientId, row => (row.StepDuration, row.StepDescription)));
        Assert.Equal("Prepare", await RowAsync<CachedProtocolSection, string?>(section.ClientId, row => row.SectionDescription));
        Assert.Equal((4, false), await RowAsync<CachedStepReagent, (double, bool)>(use.ClientId, row => (row.Quantity, row.Scalable)));
        Assert.Empty(await harness.EntriesAsync());
    }

    [Fact]
    public async Task ARefusedChangeLeavesTheStepAsItWas()
    {
        await SaveAllAsync();
        harness.On("PATCH steps/3/", """{"detail": "Not yours."}""", HttpStatusCode.Forbidden);
        harness.On("DELETE steps/3/", (_, _) => SyncHarness.NoConnection());

        await Assert.ThrowsAsync<ApiHttpException>(
            () => RunAsync(new RecordEdit.EditStep(step.ClientId), ("description", "<p>Mix</p>")));
        await Assert.ThrowsAsync<ApiTransportException>(() => RunAsync(new RecordEdit.DeleteStep(step.ClientId)));
        Assert.Equal("<p>Spin</p>", await RowAsync<CachedProtocolStep, string>(step.ClientId, row => row.StepDescription));
    }

    [Fact]
    public async Task DeletingAProtocolRemovesWhatWasRecordedOnItsStepsButNotTheSession()
    {
        await SaveAllAsync();
        var session = new CachedSession { Name = "Run", Enabled = true, Status = "running", ProtocolClientIds = [protocol.ClientId] };
        await harness.SaveAsync(session);
        await RunAsync(new RecordEdit.AddNote(session.ClientId, step.ClientId, NoteInput.Text), ("body", "Cloudy"));
        await RunAsync(new RecordEdit.AddNote(session.ClientId, null, NoteInput.Text), ("body", "Late start"));
        await RunAsync(new RecordEdit.ChangeTimer(session.ClientId, step.ClientId, TimeKeeperAction.Start));
        harness.On("DELETE protocols/1/", "", HttpStatusCode.NoContent);

        Assert.True((await RunAsync(new RecordEdit.DeleteProtocol(protocol.ClientId))).ClosesRecord);

        Assert.Equal(OutboxOperationType.CreateSessionTextAnnotation, Assert.Single(await harness.EntriesAsync()).OperationType);
        Assert.Equal(0, await harness.ReadAsync(async context =>
            await context.Protocols.CountAsync(Cancellation) + await context.ProtocolSections.CountAsync(Cancellation)
            + await context.ProtocolSteps.CountAsync(Cancellation) + await context.StepReagents.CountAsync(Cancellation)
            + await context.StepAnnotations.CountAsync(Cancellation) + await context.TimeKeepers.CountAsync(Cancellation)));
        Assert.Equal(1, await harness.ReadAsync(context => context.Sessions.CountAsync(Cancellation)));
        Assert.NotNull(await RecordPage.For(Source, new RecordLink.Session(session.ClientId)).LoadAsync([], Cancellation));
    }

    [Fact]
    public async Task AnUnsentStepIsChangedAndDeletedOnThisComputer()
    {
        await SaveAllAsync();
        await RunAsync(new RecordEdit.AddStep(section.ClientId), ("description", "<p>Wash</p>"));
        var added = Assert.Single(await harness.EntriesAsync()).RelatedClientId;
        Assert.Equal(8, await RowAsync<CachedProtocolStep, int>(added, row => row.Order));

        await RunAsync(new RecordEdit.EditStep(added), ("description", "<p>Rinse</p>"));
        Assert.Equal("<p>Rinse</p>", await RowAsync<CachedProtocolStep, string>(added, row => row.StepDescription));
        await RunAsync(new RecordEdit.DeleteStep(added));
        Assert.Empty(await harness.EntriesAsync());
        Assert.Empty(harness.Requests);
    }

    [Theory]
    [InlineData(true, "PATCH ratings/5/")]
    [InlineData(false, "POST ratings/")]
    public async Task ARatingIsAddedOnceAndThenChanged(bool exists, string sent)
    {
        const string Rating = """{"id": 5, "protocol": 1, "complexity_rating": 7, "duration_rating": 2}""";
        await SaveAllAsync();
        await harness.SaveAsync(new InstanceMetadata { CurrentUserId = 1 });
        harness.On("GET ratings/", exists ? SyncHarness.Page(Rating) : SyncHarness.Page()).On(sent, Rating);

        await RunAsync(new RecordEdit.RateProtocol(protocol.ClientId), ("complexity", 7.0), ("duration", 2.0));

        Assert.Equal(["GET ratings/", sent, "GET ratings/"], harness.Requests.Select(request => request.Route));
    }

    [Fact]
    public async Task ReagentAmountsAreCheckedBeforeTheyAreSaved()
    {
        await SaveAllAsync();
        var form = await new RecordEditor(Source).OpenAsync(new RecordEdit.AttachReagent(step.ClientId), Cancellation);
        var values = form.CreateValues();
        Assert.Equal("Reagent is needed.", form.ProblemWith(values));
        values["reagent"] = new ReagentName("Taq", "");
        values["quantity"] = 0.0;
        Assert.Equal("Choose the reagent's unit.", form.ProblemWith(values));
        values["reagent"] = new ReagentName("Taq", "uL");
        Assert.Equal("The quantity has to be more than zero.", form.ProblemWith(values));
        values["quantity"] = 1.0;
        values["factor"] = null;
        Assert.Null(form.ProblemWith(values));
        values["scalable"] = true;
        Assert.Equal("The scale factor has to be more than zero.", form.ProblemWith(values));
    }

    [Theory]
    [InlineData(1L, false, true, true)]
    [InlineData(2L, false, true, false)]
    [InlineData(3L, false, false, false)]
    [InlineData(3L, true, true, true)]
    public async Task OnlyOwnersEditorsAndStaffAreOfferedChanges(long user, bool isStaff, bool canEdit, bool canShare)
    {
        protocol.EditorServerIds = [2];
        await SaveAllAsync();
        await harness.SaveAsync(new InstanceMetadata { CurrentUserId = user, IsStaff = isStaff });

        var page = await PageAsync(new RecordLink.Protocol(protocol.ClientId));

        Assert.Equal(canEdit, page.Edits.Any(option => option.Label == "Delete Protocol"));
        Assert.Equal(canEdit, page.Sections[0].Edits.Count > 0 && page.Sections[0].Items[0].Edits.Count > 0);
        Assert.Equal(canShare, page.Edits.Any(option => option.Label == "Manage Access"));
        Assert.Contains(page.Edits, option => option.Label == "Rate Protocol");
    }

    [Fact]
    public async Task AnOfflineNotebookEditsEverythingWithoutAServer()
    {
        await SaveAllAsync();
        await RunAsync(Offline, new RecordEdit.EditProtocol(protocol.ClientId), ("title", "Cell lysis"));
        await RunAsync(Offline, new RecordEdit.RemoveStepReagent(use.ClientId));
        await RunAsync(Offline, new RecordEdit.DeleteSection(section.ClientId));

        var page = await RecordPage.For(Offline, new RecordLink.Protocol(protocol.ClientId)).LoadAsync([], Cancellation);
        Assert.Equal(("Cell lysis", "Steps"), (page!.Title, Assert.Single(page.Sections).Title));
        Assert.DoesNotContain(page.Edits, option => option.Label is "Rate Protocol" or "Manage Access" or "Export as Web Page");
        Assert.Empty(harness.Requests);
        Assert.Empty(await harness.EntriesAsync());
    }

    [Theory]
    [InlineData("https://cupcake.example/export?token=x", true)]
    [InlineData("file:///c:/windows/notepad.exe", false)]
    public async Task AnExportOpensOnlyAWebAddress(string address, bool opens)
    {
        await SaveAllAsync();
        harness.On("GET protocols/1/get_export_url/", $$"""{"download_url": "{{address}}"}""");
        var export = RunAsync(new RecordEdit.ExportProtocol(protocol.ClientId));
        if (opens)
        {
            Assert.Equal(address, (await export).OpensPage!.AbsoluteUri);
        }
        else
        {
            await Assert.ThrowsAsync<SyncException>(() => export);
        }
    }

    private static async Task<EditResult> RunAsync(BrowseSource source, RecordEdit edit, params (string Key, object? Value)[] entries)
    {
        var form = await new RecordEditor(source).OpenAsync(edit, Cancellation);
        var values = form.CreateValues();
        foreach (var (key, value) in entries)
        {
            values[key] = value;
        }

        return await form.SubmitAsync(values, Cancellation);
    }

    private Task<EditResult> RunAsync(RecordEdit edit, params (string Key, object? Value)[] entries) => RunAsync(Source, edit, entries);

    private Task SaveAllAsync() => harness.SaveAsync(protocol, taq, use);

    private async Task<DetailPage> PageAsync(RecordLink link) =>
        Assert.IsType<DetailPage>(await RecordPage.For(Source, link).LoadAsync([], Cancellation));

    private async Task<RecordEdit> FindAsync(RecordLink link, string label)
    {
        var page = await PageAsync(link);
        return page.Edits
            .Concat(page.Sections.SelectMany(part => part.Edits.Concat(part.Items.SelectMany(item => item.Edits))))
            .First(option => option.Label == label).Edit;
    }

    private async Task<TValue> RowAsync<TRow, TValue>(Guid clientId, Func<TRow, TValue> read)
        where TRow : class, IServerLinked =>
        read(await harness.RowAsync<TRow>(clientId));
}

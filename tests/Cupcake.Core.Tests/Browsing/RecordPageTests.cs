using Cupcake.Core.Browsing;
using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Cupcake.Core.Tests.Sync;
using Xunit;

namespace Cupcake.Core.Tests.Browsing;

public sealed class RecordPageTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2027, 3, 10, 12, 0, 0, TimeSpan.Zero);
    private readonly SyncHarness harness = new();
    private readonly BrowseSource source;
    private readonly CachedProtocol protocol = new() { ProtocolTitle = "Lysis", ProtocolDescription = "<p>Cells</p>", Enabled = true, ServerId = 1 };
    private readonly CachedProtocolStep step;
    private readonly CachedSession session;

    public RecordPageTests()
    {
        source = new BrowseSource(harness.Notebook, harness.Sync, () => false, new FixedClock(Now));
        var section = new CachedProtocolSection
        {
            Order = 0, SectionDescription = "<b>Setup</b>", SectionDuration = 90, ProtocolClientId = protocol.ClientId,
        };
        step = new CachedProtocolStep { ServerId = 3, Order = 0, StepDescription = "Add %5.name%", StepDuration = 60, SectionClientId = section.ClientId };
        protocol.Sections.Add(section);
        section.Steps.Add(step);
        section.Steps.Add(new CachedProtocolStep { ServerId = 4, Order = 1, StepDescription = "Wait", SectionClientId = section.ClientId });
        protocol.Sections.Add(new CachedProtocolSection { Order = 1, ProtocolClientId = protocol.ClientId });
        session = new CachedSession
        {
            ServerId = 2, Name = "Run 7", Enabled = true, Status = "draft", ProtocolServerIds = [1, 99], ProtocolClientIds = [protocol.ClientId],
        };
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose() => harness.Dispose();

    [Fact]
    public async Task AProtocolListsItsStepsWithReagents()
    {
        var reagent = new CachedReagent { Name = "Urea", Unit = "g" };
        await harness.SaveAsync(
            protocol,
            reagent,
            new CachedStepReagent
            {
                ServerId = 5, StepClientId = step.ClientId, ReagentClientId = reagent.ClientId, Quantity = 2, Scalable = true, ScalableFactor = 1.5,
            },
            new CachedProtocolRating { ProtocolServerId = 1, ServerId = 1, ComplexityRating = 4, DurationRating = 2 });

        var page = await LoadAsync(new RecordLink.Protocol(protocol.ClientId));

        Assert.Equal(["Description", "Your Rating", "Setup (1m 30s)", "Untitled Section"], page.Sections.Select(section => section.Title));
        var steps = page.Sections[2].Items.Cast<StepItem>().ToList();
        Assert.Equal([(1, "Add Urea", "1m"), (2, "Wait", "")], steps.Select(item => (item.Number, item.Text.PlainText, item.Duration)));
        Assert.Equal(["Urea: 2 g (×1.5 = 3 g)"], steps[0].Reagents.Select(line => line.Text));
        Assert.Equal("This section has no steps.", page.Sections[3].EmptyMessage);
        Assert.Equal(page, await LoadAsync(new RecordLink.Protocol(protocol.ClientId)));
    }

    [Fact]
    public async Task ASessionShowsWhatWasRecordedAtEachStep()
    {
        await harness.SaveAsync(
            protocol,
            session,
            Note("text", "Turned <b>cloudy</b>", "2027-03-10T10:00:00Z", scratched: true),
            Note("audio", "audio", "2027-03-10T11:00:00Z"),
            Note("booking", "", "2027-03-10T09:00:00Z", usage: 8),
            new CachedInstrumentUsage
            {
                ServerId = 8, InstrumentServerId = 1, InstrumentName = "Astral", UsageDescription = "", Approved = true, Maintenance = false,
            },
            new CachedStepVariation { ServerId = 1, StepServerId = 3, SessionServerId = 2, VariationDescription = "On ice", VariationDuration = 120 },
            new CachedStepVariation { ServerId = 2, StepServerId = 3, SessionServerId = 6, VariationDescription = "Elsewhere", VariationDuration = 1 },
            new CachedTimeKeeper
            {
                SessionClientId = session.ClientId, StepClientId = step.ClientId, Started = true, StartTime = "2027-03-10T11:59:30Z",
                CurrentDuration = 60, OriginalDuration = 60,
            });

        var page = await LoadAsync(new RecordLink.Session(session.ClientId));

        Assert.Contains(page.Badges, badge => badge.Text == "Missing protocols");
        var shown = Assert.IsType<StepItem>(page.Sections[0].Items[0]);
        Assert.Equal(["Variation: On ice (2m)"], shown.Variations.Select(line => line.Text));
        Assert.Equal((30, 0), (shown.Timer!.RemainingAt(Now), shown.Timer.RemainingAt(Now.AddHours(1))));
        var notes = page.Sections[0].Items.OfType<NoteItem>().ToList();
        Assert.Equal(["Audio note", "Note", "Booking"], notes.Select(note => note.Label));
        Assert.Equal(NoteMedia.Audio, notes[0].File?.Media);
        Assert.True(notes[1].Scratched);
        Assert.Equal("Astral\nNo time set", notes[2].Text.PlainText);
        var tidy = await LoadAsync(new RecordLink.Session(session.ClientId), ("hidesScratched", 1));
        Assert.Equal(2, tidy.Sections[0].Items.OfType<NoteItem>().Count());
    }

    [Fact]
    public async Task AStepOpensOnItsOwnFromASession()
    {
        var second = protocol.Sections[0].Steps.Single(other => other.ClientId != step.ClientId);
        session.LastViewedStepClientId = step.ClientId;
        var other = Note("text", "Elsewhere", "2027-03-10T10:00:00Z");
        other.StepClientId = second.ClientId;
        await harness.SaveAsync(
            protocol,
            session,
            Note("text", "Cloudy", "2027-03-10T10:00:00Z"),
            Note("text", "Wrong tube", "2027-03-10T11:00:00Z", scratched: true),
            other);
        var steps = (await LoadAsync(new RecordLink.Session(session.ClientId))).Sections[0].Items.OfType<StepItem>().ToList();
        Assert.Equal(
            [new RecordLink.SessionStep(session.ClientId, step.ClientId), new RecordLink.SessionStep(session.ClientId, second.ClientId)],
            steps.Select(item => item.Window));
        Assert.All(steps, item => Assert.True(item.Window!.OnlyHasOwnWindow));

        var page = await LoadAsync(steps[0].Window!);
        Assert.Equal($"Step 1 - {session.Name}", page.Title);
        var section = Assert.Single(page.Sections);
        var shown = Assert.Single(section.Items.OfType<StepItem>());
        Assert.Equal(("Setup (1m 30s)", 1, false, null), (section.Title, shown.Number, shown.IsLastViewed, shown.Window));
        Assert.Equal(steps[0].Edits, shown.Edits);
        Assert.Equal(["Wrong tube", "Cloudy"], section.Items.OfType<NoteItem>().Select(note => note.Text.PlainText));
        Assert.Equal(["Hide crossed-out notes"], page.Choices.Select(choice => choice.Label));
        var tidy = await LoadAsync(steps[0].Window!, ("hidesScratched", 1));
        Assert.Equal("Cloudy", Assert.Single(tidy.Sections[0].Items.OfType<NoteItem>()).Text.PlainText);

        page = await LoadAsync(steps[1].Window!);
        Assert.Equal((2, "Elsewhere"), (page.Sections[0].Items.OfType<StepItem>().Single().Number, page.Sections[0].Items.OfType<NoteItem>().Single().Text.PlainText));
    }

    [Fact]
    public async Task AStepOpensOnItsOwnFromAProtocol()
    {
        await harness.SaveAsync(protocol);
        var steps = (await LoadAsync(new RecordLink.Protocol(protocol.ClientId))).Sections.SelectMany(section => section.Items).OfType<StepItem>().ToList();
        var page = await LoadAsync(steps[1].Window!);
        Assert.Equal($"Step 2 - {protocol.ProtocolTitle}", page.Title);
        var shown = Assert.IsType<StepItem>(Assert.Single(Assert.Single(page.Sections).Items));
        Assert.Equal((2, "Wait", null), (shown.Number, shown.Text.PlainText, shown.Window));
        Assert.Equal(["Edit Step", "Attach Reagent"], shown.Edits.Select(option => option.Label));
        Assert.Null(await RecordPage.For(source, new RecordLink.ProtocolStep(Guid.NewGuid())).LoadAsync([], Cancellation));
        await harness.SaveAsync(session);
        Assert.Null(await RecordPage.For(source, new RecordLink.SessionStep(session.ClientId, Guid.NewGuid())).LoadAsync([], Cancellation));
    }

    [Fact]
    public async Task ASessionAlsoShowsItsOwnNotesAndFolders()
    {
        await harness.SaveAsync(
            session,
            new CachedSessionAnnotation { SessionClientId = session.ClientId, AnnotationText = "All good", Scratched = true },
            new CachedAnnotationFolder { ServerId = 4, FolderName = "Gels", SessionServerId = 2, AnnotationsCount = 1 },
            new CachedAnnotationFolder { ServerId = 5, FolderName = "Inner", ParentFolderServerId = 4 },
            new CachedFolderAnnotation { ServerId = 6, FolderServerId = 4, AnnotationText = "Lane 1", AnnotationType = "text" });

        var notes = await LoadAsync(new RecordLink.Session(session.ClientId), ("view", 1), ("hidesScratched", 1));
        Assert.Equal("All notes are crossed out.", Assert.Single(notes.Sections).EmptyMessage);
        Assert.Empty(notes.Sections[0].Items);
        var folders = await LoadAsync(new RecordLink.Session(session.ClientId), ("view", 2));
        var link = Assert.IsType<LinkItem>(Assert.Single(folders.Sections[0].Items));
        Assert.Equal(("Gels", "0 folders, 1 note"), (link.Title, link.Detail));
        var folder = await LoadAsync(link.Link);
        Assert.Equal(["Folders", "Notes"], folder.Sections.Select(section => section.Title));
        Assert.Equal("Lane 1", Assert.IsType<NoteItem>(folder.Sections[1].Items[0]).Text.PlainText);
    }

    [Fact]
    public async Task AJobShowsItsTableBookingsAndNotes()
    {
        var project = new CachedProject { ServerId = 1, ProjectName = "Kinases" };
        var job = new CachedInstrumentJob
        {
            ServerId = 3, JobName = "Time course", Status = "in_progress", ProjectClientId = project.ClientId, MetadataTableServerId = 4,
            StaffUsernames = ["bob"],
        };
        await harness.SaveAsync(
            project,
            job,
            new CachedMetadataTable { ServerId = 4, Name = "Samples", SampleCount = 2 },
            new CachedMetadataColumn { ServerId = 1, MetadataTableServerId = 4, Name = "organism", Type = "characteristics", Mandatory = true },
            new CachedInstrumentJobAnnotation { ServerId = 5, InstrumentJobClientId = job.ClientId, AnnotationType = "booking" },
            new CachedInstrumentJobNote { InstrumentJobClientId = job.ClientId, AnnotationText = "Queue", Role = "staff", AuthorUsername = "bob" },
            new CachedInstrumentJobNote { InstrumentJobClientId = job.ClientId, AnnotationText = "Old", Scratched = true });

        var page = await LoadAsync(new RecordLink.Job(job.ClientId));

        Assert.Equal(new RecordLink.Project(project.ClientId), Assert.Single(page.Sections[0].Items.OfType<LinkItem>()).Link);
        Assert.Contains(new FieldItem("Required Empty Cells", "2", BadgeTone.Caution), Section(page, "Metadata Table").Items);
        Assert.Single(Section(page, "Bookings").Items);
        var note = Assert.IsType<NoteItem>(Assert.Single(Section(page, "Notes").Items));
        Assert.Equal(("bob", "Core staff"), (note.Author, note.Badges[0].Text));
        var all = await LoadAsync(new RecordLink.Job(job.ClientId), ("showsCrossedOut", 1));
        Assert.Equal(2, Section(all, "Notes").Items.Count);
    }

    [Fact]
    public async Task AStoredReagentShowsStockAccessAndHistory()
    {
        var stored = new CachedStoredReagent
        {
            ServerId = 1, ReagentName = "Urea", ReagentUnit = "g", StorageObjectServerId = 2, Quantity = 500, CurrentQuantity = 20.25,
            LowStockThreshold = 50, Shareable = true, AccessLabGroups = [1], AccessUsers = [4, 5], ExpirationDate = "2027-06-01",
        };
        await harness.SaveAsync(
            stored,
            new CachedStorageObject { ServerId = 1, ObjectType = "freezer", ObjectName = "Freezer" },
            new CachedStorageObject { ServerId = 2, ObjectType = "shelf", ObjectName = "Shelf", StoredAtServerId = 1 },
            new CachedReagentAction { ServerId = 1, StoredReagentClientId = stored.ClientId, ActionType = "reserve", Quantity = 2, CreatedAt = Now });

        var page = await LoadAsync(new RecordLink.StoredReagent(stored.ClientId));

        var stock = Section(page, "Stock").Items.Cast<FieldItem>().ToDictionary(field => field.Label, field => field.Value);
        Assert.Equal("Freezer > Shelf", stock["Location"]);
        Assert.Equal("20.25 g", stock["Current Quantity"]);
        Assert.Equal("1 lab group, 2 users", stock["Access"]);
        Assert.Contains("2027", stock["Expires"], StringComparison.Ordinal);
        Assert.Equal(new EntryItem("Reserve 2 g", "Just now"), Assert.Single(Section(page, "History").Items));
        Assert.Contains(page.Badges, badge => badge.Text == "Low stock");
    }

    [Fact]
    public async Task AnOfflineNotebookOpensItsFilesAndHasNothingPending()
    {
        var note = new CachedSessionAnnotation
        {
            SessionClientId = session.ClientId, AnnotationText = "Gel", AnnotationType = "image", PendingFileName = "gel.png",
        };
        session.ServerId = null;
        await harness.SaveAsync(session, note);
        Directory.CreateDirectory(harness.Notebook.Paths.AttachmentsDirectory);
        var file = Path.Combine(harness.Notebook.Paths.AttachmentsDirectory, "gel.png");
        await File.WriteAllTextAsync(file, "x", Cancellation);
        var offline = new BrowseSource(harness.Notebook, null, () => false, new FixedClock(Now));

        var page = await RecordPage.For(offline, new RecordLink.Session(session.ClientId)).LoadAsync(new DetailChoices { ["view"] = 1 }, Cancellation);

        var shown = Assert.IsType<NoteItem>(Assert.Single(page!.Sections[0].Items));
        Assert.Equal(["Local only"], shown.Badges.Select(badge => badge.Text));
        Assert.Contains(page.Badges, badge => badge.Text == "Local only");
        Assert.DoesNotContain(page.Badges, badge => badge.Text == "Pending sync");
        Assert.Equal(file, await offline.NoteFileAsync(shown.File!, Cancellation));
        File.Delete(file);
        await Assert.ThrowsAsync<SyncException>(() => offline.NoteFileAsync(shown.File!, Cancellation));
    }

    [Fact]
    public async Task ARecordThatIsNotOnThisComputerHasNoPage()
    {
        Assert.Null(await RecordPage.For(source, new RecordLink.Instrument(1)).LoadAsync([], Cancellation));
        Assert.Null(await RecordPage.For(source, new RecordLink.Job(Guid.NewGuid())).LoadAsync([], Cancellation));
    }

    private static DetailSection Section(DetailPage page, string title) => page.Sections.Single(section => section.Title == title);

    private CachedStepAnnotation Note(string type, string text, string createdAt, bool scratched = false, long? usage = null) => new()
    {
        SessionClientId = session.ClientId, StepClientId = step.ClientId, AnnotationType = type, AnnotationText = text, CreatedAt = createdAt,
        Scratched = scratched, InstrumentUsageServerId = usage,
    };

    private async Task<DetailPage> LoadAsync(RecordLink link, params (string Key, int Value)[] choices)
    {
        var selected = new DetailChoices();
        foreach (var (key, value) in choices)
        {
            selected[key] = value;
        }

        return Assert.IsType<DetailPage>(await RecordPage.For(source, link).LoadAsync(selected, Cancellation));
    }
}

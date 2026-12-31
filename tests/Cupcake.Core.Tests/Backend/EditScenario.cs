using Cupcake.Core.Browsing;
using Cupcake.Core.Browsing.Records;
using Cupcake.Core.Editing;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Storage;
using Cupcake.Core.Sync;
using Cupcake.Core.Tests.Browsing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Cupcake.Core.Tests.Backend;

public sealed class EditScenario
{
    private static readonly DateTimeOffset Now = new(2027, 3, 10, 12, 0, 0, TimeSpan.Zero);
    private readonly BackendContext backend;
    private readonly Notebook notebook;
    private readonly NotebookSync sync;
    private readonly BrowseSource source;
    private readonly string directory;

    private EditScenario(BackendContext backend, string directory)
    {
        this.backend = backend;
        this.directory = directory;
        notebook = Notebook.Open(new LocalDataPaths(directory).StandaloneNotebook);
        sync = new NotebookSync(backend.CreateSignedInClient(), notebook);
        source = new BrowseSource(notebook, sync, () => false, new FixedClock(Now));
    }

    public static async Task RunAsync(BackendContext backend)
    {
        var directory = Directory.CreateTempSubdirectory("cupcake-edits-").FullName;
        try
        {
            await backend.SignInAsync();
            await new EditScenario(backend, directory).RunAsync();
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(directory, recursive: true);
        }
    }

    private async Task RunAsync()
    {
        var protocol = await backend.PostAsync<CreateProtocolRequest, ProtocolDto>(
            "protocols/", new CreateProtocolRequest { ProtocolTitle = "Staining", Enabled = true });
        var section = await backend.PostAsync<CreateProtocolSectionRequest, SavedProtocolSectionDto>(
            "sections/", new CreateProtocolSectionRequest { Protocol = protocol.Id, SectionDescription = "Fix", Order = 0 });
        await backend.PostAsync<CreateProtocolStepRequest, ProtocolStepDto>(
            "steps/",
            new CreateProtocolStepRequest
            {
                Protocol = protocol.Id, StepSection = section.Id, StepDescription = "Add fixative", StepDuration = 60, Order = 0,
            });
        var instrument = await backend.PostAsync<CreateInstrumentRequest, InstrumentDto>(
            "instruments/",
            new CreateInstrumentRequest { InstrumentName = "Slide scanner", Enabled = true, AcceptsBookings = true, AllowOverlappingBookings = true });
        await sync.SyncAllAsync();
        using (var context = notebook.CreateContext())
        {
            context.Add(new InstanceMetadata { CurrentUserId = protocol.Owner, IsStaff = true });
            await context.SaveChangesAsync(backend.CancellationToken);
        }

        await SessionAsync(await ProtocolIdAsync(protocol.Id), instrument.Id);
        await ProtocolAsync();
        await StorageAsync();
        await InstrumentAsync();
        await JobAsync(protocol.Owner!.Value, instrument.Id);
    }

    private async Task InstrumentAsync()
    {
        var file = Path.Combine(directory, "manual.txt");
        await File.WriteAllTextAsync(file, "Read me first", backend.CancellationToken);
        var link = Assert.IsType<RecordLink.Instrument>((await EditAsync(
            new RecordEdit.NewInstrument(), ("name", "Confocal"), ("overlapping", true))).Opens);
        await ChooseAsync(await RefreshAsync(link), "Edit Instrument", ("name", "Confocal 2"), ("description", "Room 4"));
        await ChooseAsync(await RefreshAsync(link), "Disable Instrument");
        await ChooseAsync(await RefreshAsync(link), "Enable Instrument");
        await InSectionAsync("Bookings", "Book", ("description", "Slides"), ("hasEnd", true));
        await SendAsync();

        await InSectionAsync("Support", "Add Support Details", ("vendor", "Acme"), ("warranty", true), ("start", new DateOnly(2027, 1, 1)));
        await InSectionAsync("Support", "Edit", ("serial", "SN-4"), ("frequency", 90.0), ("end", new DateOnly(2028, 1, 1)));
        await InSectionAsync("Support", "Add Vendor Contact", ("name", "Kim"), ("email", "kim@acme.example"));
        await InSectionAsync("Support", "Add Manufacturer Contact", ("name", "Lee"), ("phone", "123"));
        var support = SectionOf(await RefreshAsync(link), "Support");
        Assert.Contains(new FieldItem("Serial number", "SN-4"), support.Items);
        Assert.Equal(["Kim: Vendor contact", "Lee: Manufacturer contact"], support.Items.OfType<EntryItem>().Select(row => $"{row.Title}: {row.Detail}"));
        await ChooseAsync(support.Items.OfType<EntryItem>().First(), "Remove Contact");
        Assert.Equal("Lee", Assert.Single(SectionOf(await RefreshAsync(link), "Support").Items.OfType<EntryItem>()).Title);
        await InSectionAsync("Support", "Delete Support Details");
        Assert.Empty(SectionOf(await RefreshAsync(link), "Support").Items);

        var access = await FormAsync(SectionOf(await RefreshAsync(link), "Access").Edits[0].Edit);
        var colleague = (await Assert.IsType<PeopleField>(access.Fields[0]).Search("colleague", backend.CancellationToken))
            .Single(person => person.Label == "colleague");
        await InSectionAsync("Access", "Give Access", ("people", new RowList<string>([colleague.Id])));
        await InSectionAsync("Access", "Give Access", ("people", new RowList<string>([colleague.Id])), ("manage", true));
        var permission = Assert.Single(SectionOf(await RefreshAsync(link), "Access").Items);
        await ChooseAsync(permission, "Change Access", ("book", false));
        permission = Assert.Single(SectionOf(await RefreshAsync(link), "Access").Items);
        Assert.Equal(["Can view", "Can manage"], Assert.IsType<EntryItem>(permission).Badges.Select(badge => badge.Text));
        await ChooseAsync(permission, "Remove Access");
        Assert.Empty(SectionOf(await RefreshAsync(link), "Access").Items);

        await InSectionAsync("Files", "Add File", ("file", file), ("description", "Start here"));
        var manual = Assert.Single(SectionOf(await RefreshAsync(link), "Files").Items);
        Assert.Equal("Manuals", Assert.IsType<EntryItem>(manual).Detail);
        Assert.NotNull((await ChooseAsync(manual, "Open")).OpensPage);
        await ChooseAsync(manual, "Delete File");
        Assert.Empty(SectionOf(await RefreshAsync(link), "Files").Items);

        await InSectionAsync("Maintenance", "Log Maintenance", ("description", "Align laser"));
        var log = Assert.IsType<LinkItem>(Assert.Single(SectionOf(await RefreshAsync(link), "Maintenance").Items)).Link;
        await ChooseAsync(await RefreshAsync(log), "Mark as Completed");
        await EditAsync(SectionOf(await RefreshAsync(log), "Attachments").Edits[0].Edit, ("notes", "Power is up 5%"));
        await EditAsync(SectionOf(await RefreshAsync(log), "Attachments").Edits[1].Edit, ("file", file));
        var page = await RefreshAsync(log);
        Assert.Equal("Completed", Assert.Single(page.Badges).Text);
        Assert.Equal(["Power is up 5%", ""], SectionOf(page, "Attachments").Items.Cast<EntryItem>().Select(row => row.Text).OrderDescending());
        foreach (var attachment in SectionOf(page, "Attachments").Items)
        {
            await ChooseAsync(attachment, "Delete");
        }

        Assert.Empty(SectionOf(await RefreshAsync(log), "Attachments").Items);
        await ChooseAsync(await RefreshAsync(link), "Delete Instrument");
        await sync.SyncAllAsync();
        Assert.Null(await RecordPage.For(source, link).LoadAsync([], backend.CancellationToken));

        async Task InSectionAsync(string title, string label, params (string Key, object? Value)[] entries) =>
            await EditAsync(SectionOf(await RefreshAsync(link), title).Edits.Single(option => option.Label == label).Edit, entries);
    }

    private async Task JobAsync(long user, long instrument)
    {
        var group = await backend.PostAsync<CreateLabGroupRequest, LabGroupDto>(
            "lab-groups/", new CreateLabGroupRequest { Name = "Imaging core", AllowProcessJobs = true });
        var table = await backend.PostAsync<CreateMetadataTableRequest, MetadataTableDto>(
            "metadata-tables/", new CreateMetadataTableRequest { Name = "Slides", SampleCount = 2 });
        await sync.SyncAllAsync();
        var project = Assert.IsType<RecordLink.Project>((await EditAsync(new RecordEdit.NewProject(), ("name", "Kinases"))).Opens);
        var link = Assert.IsType<RecordLink.Job>((await EditAsync(
            new RecordEdit.NewJob(), ("name", "Slides"), ("project", project.ClientId.ToString()))).Opens);
        await SendAsync();
        await ChooseAsync(await OpenAsync(project), "Edit Project", ("name", "Kinases 2"), ("description", "Rabs"));
        await ChooseAsync(
            await RefreshAsync(link), "Edit Job Details", ("name", "Slides B"), ("samples", 2.0), ("engine", "DIA-NN"), ("version", "2.0"));
        await InSectionAsync("Funding", "Edit Funding", ("funder", "MRC"), ("costCenter", "K-1"));
        await InSectionAsync("Assignment", "Change Lab Group", ("group", Text(group.Id)));
        await InSectionAsync("Assignment", "Assign Staff", ("staff", new RowList<string>([Text(user)])));
        await ChooseAsync(await RefreshAsync(link), "Change Project", ("project", ""));
        using (var context = notebook.CreateContext())
        {
            var job = await context.InstrumentJobs.SingleAsync(row => row.ClientId == link.ClientId, backend.CancellationToken);
            await backend.PatchAsync<AttachMetadataTableRequest, InstrumentJobDto>(
                $"instrument-jobs/{job.ServerId}/", new AttachMetadataTableRequest { MetadataTable = table.Id });
        }

        await InSectionAsync("Bookings", "Book Instrument", ("instrument", Text(instrument)), ("description", "Slides B"));
        await InSectionAsync("Notes", "Add Note", ("role", "staff"), ("body", "Ready"));
        await InSectionAsync("Notes", "Add Sketch", ("body", """{"width": 10, "height": 10, "strokes": []}"""));
        await NameSketchAsync();
        await SendAsync();
        await ChooseAsync(await RefreshAsync(link), "Submit Job");
        await sync.SyncAllAsync();

        var page = await RefreshAsync(link);
        Assert.Equal(("Slides B", "Submitted"), (page.Title, page.Badges[0].Text));
        Assert.Contains(new FieldItem("Funder", "MRC"), SectionOf(page, "Funding").Items);
        Assert.Contains(new FieldItem("Staff", BackendContext.Username), SectionOf(page, "Assignment").Items);
        Assert.Equal("Slide scanner", Assert.IsType<EntryItem>(Assert.Single(SectionOf(page, "Bookings").Items)).Title);
        var notes = SectionOf(page, "Notes").Items.Cast<NoteItem>().ToList();
        Assert.Equal(["Note", "Sketch note"], notes.Select(note => note.Label).Order());
        await ChooseAsync(notes.Single(note => note.Label == "Note"), "Cross Out");
        Assert.Equal("Sketch note", Assert.IsType<NoteItem>(Assert.Single(SectionOf(await RefreshAsync(link), "Notes").Items)).Label);
        await ChooseAsync(notes.Single(note => note.Label == "Sketch note"), "Delete Note");
        await ChooseAsync(page, "Cancel Job");
        page = await RefreshAsync(link, ("showsCrossedOut", 1));
        Assert.Equal("Cancelled", page.Badges[0].Text);
        var kept = Assert.IsType<NoteItem>(Assert.Single(SectionOf(page, "Notes").Items));
        Assert.Equal(("Note", true), (kept.Label, kept.Scratched));

        Assert.Equal("Kinases 2", (await RefreshAsync(project)).Title);
        await ChooseAsync(await RefreshAsync(project), "Delete Project");
        await sync.SyncAllAsync();
        Assert.Null(await RecordPage.For(source, project).LoadAsync([], backend.CancellationToken));

        async Task InSectionAsync(string title, string label, params (string Key, object? Value)[] entries) =>
            await EditAsync(SectionOf(await RefreshAsync(link), title).Edits.Single(option => option.Label == label).Edit, entries);

        async Task NameSketchAsync()
        {
            using var context = notebook.CreateContext();
            var sketch = await context.InstrumentJobNotes.SingleAsync(row => row.PendingFileName != null, backend.CancellationToken);
            var attachments = notebook.Paths.AttachmentsDirectory;
            File.Move(Path.Combine(attachments, sketch.PendingFileName!), Path.Combine(attachments, "sketch.json"));
            sketch.PendingFileName = "sketch.json";
            await context.SaveChangesAsync(backend.CancellationToken);
        }
    }

    private static string Text(long id) => id.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private async Task StorageAsync()
    {
        var browser = new StorageBrowser(source);
        await EditAsync(new RecordEdit.NewLocation(null), ("name", "Cold room"), ("type", "room"));
        var room = await LocationAsync(null, "Cold room");
        await EditAsync(new RecordEdit.NewLocation(room), ("name", "Box 1"), ("type", "box"), ("description", "Blue"));
        var box = await LocationAsync(room, "Box 1");
        await EditAsync(new RecordEdit.EditLocation(box), ("name", "Box 2"), ("description", ""));
        Assert.Equal(box, await LocationAsync(room, "Box 2"));

        var link = (await EditAsync(
            new RecordEdit.NewStoredReagent(box), ("reagent", new ReagentName("Trypsin", "ug")), ("quantity", 20.0), ("weight", 23300.5),
            ("expires", true), ("expiresOn", new DateOnly(2027, 8, 1)))).Opens!;
        await SendAsync();
        await ChooseAsync(await OpenAsync(link), "Record Action", ("quantity", 5.0), ("notes", "Digest"));
        await ChooseAsync(await OpenAsync(link), "Edit Reagent", ("location", room.ToString(System.Globalization.CultureInfo.InvariantCulture)), ("expires", false), ("lowStock", 16.0));
        await SendAsync();
        await EditAsync(SectionOf(await OpenAsync(link), "Notifications").Edits[0].Edit, ("notify", true));
        await EditAsync(SectionOf(await OpenAsync(link), "Notifications").Edits[0].Edit, ("notify", false), ("notifyExpiry", true));
        var document = await FormAsync(SectionOf(await OpenAsync(link), "Documents").Edits[0].Edit);
        Assert.NotEmpty(Assert.IsType<ChoiceField>(document.Fields[0]).Options);
        await EditAsync(SectionOf(await OpenAsync(link), "Documents").Edits[0].Edit, ("notes", "Keep frozen"));

        await sync.SyncAllAsync();
        var page = await RefreshAsync(link);
        Assert.Equal(
            ["Location: Cold room", "Quantity: 20 ug", "Current Quantity: 15 ug", "Molecular Weight: 23300.5 g/mol", "Low Stock Threshold: 16 ug", "Access: Private"],
            SectionOf(page, "Stock").Items.Cast<FieldItem>().Select(field => $"{field.Label}: {field.Value}"));
        Assert.Equal(
            [new FieldItem("Low Stock", "Off"), new FieldItem("Expiry", "On")], SectionOf(page, "Notifications").Items);
        await EditAsync(SectionOf(page, "Documents").Items[0].Edits[0].Edit);
        Assert.Empty(SectionOf(await RefreshAsync(link), "Documents").Items);

        await EditAsync(new RecordEdit.DeleteLocation(room));
        Assert.Null(await RecordPage.For(source, link).LoadAsync([], backend.CancellationToken));
        await sync.SyncAllAsync();
        Assert.DoesNotContain((await browser.ListAsync(new BrowseQuery(), backend.CancellationToken)).Rows, row => row.Title == "Cold room");

        async Task<long> LocationAsync(long? parent, string name) => Assert.IsType<RecordLink.Location>(
            (await browser.ListAsync(new BrowseQuery { Location = parent }, backend.CancellationToken)).Rows.Single(row => row.Title == name).Link).ServerId;
    }

    private static DetailSection SectionOf(DetailPage page, string title) => page.Sections.Single(section => section.Title == title);

    private async Task ProtocolAsync()
    {
        var link = (await EditAsync(new RecordEdit.NewProtocol(), ("title", "PCR"), ("description", "<p>Hot <strong>start</strong></p>"))).Opens!;
        await ChooseAsync(await OpenAsync(link), "Add Section", ("name", "Mix"));
        var section = (await OpenAsync(link)).Sections[1];
        await EditAsync(section.Edits.Single(option => option.Label == "Add Step").Edit, ("description", "<p>Add enzyme</p>"), ("duration", 90));
        await ChooseAsync((await OpenAsync(link)).Sections[1].Items[0], "Attach Reagent", ("reagent", new ReagentName("Taq", "uL")), ("quantity", 0.5));
        await SendAsync();

        var step = Assert.IsType<StepItem>((await OpenAsync(link)).Sections[1].Items[0]);
        var form = await FormAsync(step.Edits.Single(option => option.Label == "Edit Step").Edit);
        var token = Assert.IsType<RichTextField>(form.Fields[0]).Tokens[0].Id;
        await ChooseAsync(step, "Edit Step", ("description", $"<p>Add {token}</p>"), ("duration", null));
        await EditAsync(step.Reagents[0].Edits[0].Edit, ("quantity", 2.0), ("scalable", true), ("factor", 3.0));
        await EditAsync(section.Edits.Single(option => option.Label == "Rename Section").Edit, ("name", "Prepare"));
        await ChooseAsync(await OpenAsync(link), "Edit Protocol", ("title", "Hot start PCR"), ("public", true));
        await ChooseAsync(await OpenAsync(link), "Rate Protocol", ("complexity", 3.0), ("duration", 8.0));
        await ChooseAsync(await OpenAsync(link), "Rate Protocol", ("complexity", 4.0), ("duration", 8.0));
        Assert.Equal("http", (await ChooseAsync(await OpenAsync(link), "Export as Web Page")).OpensPage!.Scheme);

        await sync.SyncAllAsync();
        var page = await RefreshAsync(link);
        Assert.Equal(("Hot start PCR", "Prepare"), (page.Title, page.Sections[^1].Title));
        Assert.Equal([new FieldItem("Complexity", "4"), new FieldItem("Duration", "8")], page.Sections[1].Items);
        step = Assert.IsType<StepItem>(page.Sections[^1].Items[0]);
        Assert.Equal(("Add Taq", "", "Taq: 2 uL (×3 = 6 uL)"), (step.Text.PlainText, step.Duration, step.Reagents[0].Text));

        await EditAsync(step.Reagents[0].Edits[1].Edit);
        await ChooseAsync(step, "Delete Step");
        await EditAsync(page.Sections[^1].Edits.Single(option => option.Label == "Delete Section").Edit);
        await ChooseAsync(page, "Delete Protocol");
        await sync.SyncAllAsync();
        Assert.Null(await RecordPage.For(source, link).LoadAsync([], backend.CancellationToken));
    }

    private async Task SessionAsync(Guid protocol, long instrument)
    {
        var session = Assert.IsType<RecordLink.Session>((await EditAsync(new RecordEdit.NewSession(protocol), ("name", "Slides A"))).Opens);
        await SendAsync();
        var step = Assert.IsType<StepItem>((await OpenAsync(session)).Sections[0].Items[0]);
        await ChooseAsync(step, "Start Timer");
        await ChooseAsync(step, "Add Note", ("body", "Looks even"));
        await SendAsync();
        var page = await RefreshAsync(session);
        step = Assert.IsType<StepItem>(page.Sections[0].Items[0]);
        Assert.True(step.Timer!.IsRunning);
        await ChooseAsync(step, "Stop Timer");
        await ChooseAsync(step, "Reset Timer");
        await ChooseAsync(step, "Add Variation", ("description", "Cold"), ("duration", 30));
        await ChooseAsync(
            step, "Book Instrument", ("instrument", instrument.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        await SendAsync();

        page = await RefreshAsync(session);
        step = Assert.IsType<StepItem>(page.Sections[0].Items[0]);
        Assert.Equal((false, 60), (step.Timer!.IsRunning, step.Timer.Seconds));
        await EditAsync(Assert.Single(step.Variations).Edit!.Edit);
        var notes = page.Sections[0].Items.OfType<NoteItem>().ToList();
        Assert.Equal(["Booking", "Note"], notes.Select(note => note.Label).Order());
        var written = notes.Single(note => note.Label == "Note");
        await ChooseAsync(written, "Cross Out");
        page = await RefreshAsync(session);
        written = page.Sections[0].Items.OfType<NoteItem>().Single(note => note.Label == "Note");
        Assert.True(written.Scratched);
        await ChooseAsync(written, "Delete Note");
        page = await RefreshAsync(session);
        Assert.Equal("Booking", Assert.Single(page.Sections[0].Items.OfType<NoteItem>()).Label);
        Assert.Empty(Assert.IsType<StepItem>(page.Sections[0].Items[0]).Variations);

        await FoldersAsync(session);
        await ChooseAsync(page, "Edit Session", ("name", "Slides B"), ("public", false));
        var form = await FormAsync(page.Edits.Single(option => option.Label == "Manage Access").Edit);
        var colleague = (await Assert.IsType<PeopleField>(form.Fields[1]).Search("colleague", backend.CancellationToken))
            .Single(person => person.Label == "colleague");
        var values = form.CreateValues();
        values["viewers"] = new RowList<string>([colleague.Id]);
        await form.SubmitAsync(values, backend.CancellationToken);
        Assert.Equal([colleague], Assert.IsType<PeopleField>((await FormAsync(new RecordEdit.ManageAccess(session))).Fields[1]).People);
        Assert.Equal("Slides B", (await RefreshAsync(session)).Title);
        await ChooseAsync(page, "Delete Session");
        Assert.Null(await RecordPage.For(source, session).LoadAsync([], backend.CancellationToken));
        await sync.SyncAllAsync();
        Assert.Null(await RecordPage.For(source, session).LoadAsync([], backend.CancellationToken));
    }

    private async Task FoldersAsync(RecordLink session)
    {
        var folders = (await RefreshAsync(session, ("view", 2))).Sections[0];
        await EditAsync(Assert.Single(folders.Edits).Edit, ("name", "Gels"));
        await EditAsync(folders.Edits[0].Edit, ("name", "Blots"));
        var gels = await FolderAsync(session, "Gels");
        var page = await RefreshAsync(gels);
        await ChooseAsync(page, "New Folder", ("name", "Day 1"));
        await ChooseAsync(page, "Add Note", ("note", "Lane 1"));
        await ChooseAsync(page, "Rename", ("name", "All gels"));
        page = await RefreshAsync(gels);
        Assert.Equal("Lane 1", Assert.IsType<NoteItem>(Assert.Single(page.Sections[1].Items)).Text.PlainText);

        var day = Assert.IsType<LinkItem>(Assert.Single(page.Sections[0].Items)).Link;
        await ChooseAsync(await RefreshAsync(day), "Move", ("destination", "top"));
        Assert.Equal(["All gels", "Blots", "Day 1"], await NamesAsync(session));
        var blots = Assert.IsType<RecordLink.Folder>(await FolderAsync(session, "Blots"));
        await ChooseAsync(
            await RefreshAsync(gels), "Move", ("destination", blots.ServerId.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        Assert.Equal(["Blots", "Day 1"], await NamesAsync(session));
        Assert.Equal("All gels", Assert.IsType<LinkItem>(Assert.Single((await RefreshAsync(blots)).Sections[0].Items)).Title);
        await ChooseAsync(await RefreshAsync(blots), "Delete Folder");
        Assert.Equal(["Day 1"], await NamesAsync(session));
    }

    private async Task<IEnumerable<string>> NamesAsync(RecordLink session) =>
        (await RefreshAsync(session, ("view", 2))).Sections[0].Items.Cast<LinkItem>().Select(link => link.Title);

    private async Task<RecordLink> FolderAsync(RecordLink session, string name) =>
        (await RefreshAsync(session, ("view", 2))).Sections[0].Items.Cast<LinkItem>().Single(link => link.Title == name).Link;

    private async Task<Guid> ProtocolIdAsync(long serverId)
    {
        using var context = notebook.CreateContext();
        return (await context.Protocols.SingleAsync(row => row.ServerId == serverId, backend.CancellationToken)).ClientId;
    }

    private async Task SendAsync()
    {
        await sync.ReplayOutboxAsync();
        Assert.Empty(await sync.Changes.ListAsync(backend.CancellationToken));
    }

    private Task<EditForm> FormAsync(RecordEdit edit) => new RecordEditor(source).OpenAsync(edit, backend.CancellationToken);

    private async Task<EditResult> EditAsync(RecordEdit edit, params (string Key, object? Value)[] entries)
    {
        var form = await FormAsync(edit);
        var values = form.CreateValues();
        foreach (var (key, value) in entries)
        {
            values[key] = value;
        }

        return await form.SubmitAsync(values, backend.CancellationToken);
    }

    private Task<EditResult> ChooseAsync(DetailItem item, string label, params (string Key, object? Value)[] entries) =>
        EditAsync(item.Edits.Single(option => option.Label == label).Edit, entries);

    private Task<EditResult> ChooseAsync(DetailPage page, string label, params (string Key, object? Value)[] entries) =>
        EditAsync(page.Edits.Single(option => option.Label == label).Edit, entries);

    private Task<DetailPage> RefreshAsync(RecordLink link, params (string Key, int Value)[] choices) => OpenAsync(link, refreshes: true, choices);

    private Task<DetailPage> OpenAsync(RecordLink link) => OpenAsync(link, refreshes: false, []);

    private async Task<DetailPage> OpenAsync(RecordLink link, bool refreshes, (string Key, int Value)[] choices)
    {
        var selected = new DetailChoices();
        foreach (var (key, value) in choices)
        {
            selected[key] = value;
        }

        var page = RecordPage.For(source, link);
        if (refreshes)
        {
            await page.RefreshAsync(selected, includesNotes: true, backend.CancellationToken);
        }

        return Assert.IsType<DetailPage>(await page.LoadAsync(selected, backend.CancellationToken));
    }
}

using Cupcake.Core.Browsing;
using Cupcake.Core.Browsing.Records;
using Cupcake.Core.Editing;
using Cupcake.Core.Metadata.Sheets;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Networking.Metadata;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Storage;
using Cupcake.Core.Sync;
using Cupcake.Core.Tests.Browsing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Cupcake.Core.Tests.Backend;

public sealed partial class EditScenario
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
        sync = new NotebookSync(backend.CreateSignedInClient(), notebook, connect: BackendContext.ConnectNeverAsync);
        source = new BrowseSource(notebook, sync, () => false, new FixedClock(Now));
    }

    public static Task RunAsync(BackendContext backend) => RunAsync(backend, scenario => scenario.RunAsync());

    private static async Task RunAsync(BackendContext backend, Func<EditScenario, Task> run)
    {
        var directory = Directory.CreateTempSubdirectory("cupcake-edits-").FullName;
        try
        {
            await backend.SignInAsync();
            await run(new EditScenario(backend, directory));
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
        await SignedInAsync(protocol.Owner);
        await SessionAsync(await ProtocolIdAsync(protocol.Id), instrument.Id);
        await ProtocolAsync();
        await StorageAsync();
        await InstrumentAsync();
        await JobAsync(protocol.Owner!.Value, instrument.Id);
        await MetadataAsync();
    }

    private async Task SignedInAsync(long? user)
    {
        using var context = notebook.CreateContext();
        context.Add(new InstanceMetadata { CurrentUserId = user, IsStaff = true });
        await context.SaveChangesAsync(backend.CancellationToken);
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

    private async Task SheetAsync(RecordLink link)
    {
        const string Part = "characteristics[organism part]";
        var editor = new SheetEditor(source);
        var sheet = (await RefreshAsync(link)).Sheet!;
        var index = sheet.Columns.Index().Single(column => column.Item.Title == Part).Index;
        var fill = SheetEdit.FillSeries(sheet, new SheetRange(new SheetPosition(index, 1)), new SampleSeries("lobe {n}", 1, 1, 0));
        Assert.Equal("Fill Series: 3 cells updated", (await editor.ApplyAsync(fill, backend.CancellationToken)).Status);
        Assert.Equal(["lobe 1", "lobe 2", "lobe 3"], ValuesIn(await RefreshAsync(link)));
        Assert.Equal("Undo Fill Series: 3 cells updated", (await editor.UndoAsync(backend.CancellationToken)).Status);
        Assert.Equal(["unknown", "unknown", "unknown"], ValuesIn(await RefreshAsync(link)));

        await backend.PostAsync<UpdateColumnValueRequest, UpdateColumnValueResponse>(
            $"metadata-columns/{sheet.Columns[index].Id}/update_column_value/",
            new UpdateColumnValueRequest { Value = "liver", ValueType = ColumnValueUpdateType.SampleSpecific, SampleIndices = [2] });
        var refused = await editor.ApplyAsync(fill, backend.CancellationToken);
        Assert.Equal($"The column {Part} changed on the server. The latest values are now shown.", refused.Problem);
        Assert.Equal(["unknown", "liver", "unknown"], ValuesIn(await OpenAsync(link)));

        IEnumerable<string> ValuesIn(DetailPage page) => page.Sheet!.Columns[index].Cells.Select(cell => cell.Value);
    }

    private async Task ToolsAsync(RecordLink.MetadataTable link)
    {
        const string Organism = "characteristics[organism]";
        const string Part = "characteristics[organism part]";
        var before = (await RefreshAsync(link)).Sheet!;
        var organism = before.Columns.Single(column => column.Title == Organism).Id;
        var part = before.Columns.Single(column => column.Title == Part).Id;
        var combined = await EditAsync(
            new RecordEdit.AutofillColumn(part),
            ("mode", "combinations"),
            ("target", 3.0),
            ("strategy", "Sequential"),
            ("variations", new RowList<AutofillVariation>(
                [new($"{part}", VariationKind.List) { Values = "liver, brain" }, new($"{organism}", VariationKind.Pattern) { Pattern = "strain {i}", Count = 3 }])));
        Assert.Equal("Modified 3 samples across 2 columns.", combined.Report!.Message);
        Assert.Equal(["liver", "brain", "liver"], await ValuesAsync(Part));
        Assert.Equal(["strain 1", "strain 2", "strain 3"], await ValuesAsync(Organism));

        var pools = new RecordLink.SamplePools(link.ServerId);
        await EditAsync(new RecordEdit.NewSamplePool(link.ServerId), ("name", "Pool A"), ("pooledOnly", "1-2"), ("reference", true));
        var page = await RefreshAsync(pools);
        var pool = Assert.IsType<EntryItem>(Assert.Single(page.Sections[0].Items));
        Assert.Equal(("Pool A", "2 samples", "Only in this pool: 1-2"), (pool.Title, pool.Detail, pool.Text));
        Assert.Contains(page.Sections[1].Items, item => item is FieldItem { Label: Part });
        await ChooseAsync(pool, "Edit Sample Pool", ("name", "Pool B"), ("independent", "3"), ("reference", false));
        pool = Assert.IsType<EntryItem>(Assert.Single((await RefreshAsync(pools)).Sections[0].Items));
        Assert.Equal(("Pool B", "3 samples"), (pool.Title, pool.Detail));
        Assert.Empty(pool.Badges);

        var replaced = await EditAsync(new RecordEdit.ReplaceColumnValue(part), ("find", "liver"), ("replace", "kidney"));
        Assert.StartsWith("2 samples updated", replaced.Report!.Message, StringComparison.Ordinal);
        Assert.Equal(["kidney", "brain", "kidney"], await ValuesAsync(Part));
        Assert.Equal(
            "No matching values were found.",
            (await EditAsync(new RecordEdit.ReplaceColumnValue(part), ("find", "nothing"), ("replace", "kidney"))).Report!.Message);
        await ChooseAsync(pool, "Delete Sample Pool");
        Assert.Empty((await RefreshAsync(pools)).Sections[0].Items);
        await FilesAsync(link);
        Assert.Equal(["kidney", "heart", "kidney"], await ValuesAsync(Part));

        async Task<IEnumerable<string>> ValuesAsync(string title) =>
            (await RefreshAsync(link)).Sheet!.Columns.Single(column => column.Title == title).Cells.Select(cell => cell.Value);
    }

    private async Task FilesAsync(RecordLink.MetadataTable link)
    {
        var tasks = new RecordLink.ServerTasks();
        await ChooseAsync(await RefreshAsync(link), "Export", ("namesTool", true));
        var export = Assert.IsType<EntryItem>((await FinishAsync(tasks)).Sections[0].Items[0]);
        Assert.Equal(("Success", BadgeTone.Good), (export.Badges[0].Text, export.Badges[0].Tone));
        var path = Path.Combine(directory, "table.sdrf.tsv");
        using (var file = (await ChooseAsync(export, "Download")).File!)
        {
            Assert.EndsWith(".tsv", file.Name, StringComparison.Ordinal);
            await file.SaveToAsync(path, backend.CancellationToken);
        }

        var text = await File.ReadAllTextAsync(path, backend.CancellationToken);
        Assert.Contains("characteristics[organism part]", text, StringComparison.Ordinal);
        Assert.Contains("cupcake-windows v", text, StringComparison.Ordinal);
        await File.WriteAllTextAsync(path, text.Replace("brain", "heart", StringComparison.Ordinal), backend.CancellationToken);
        await ChooseAsync(await RefreshAsync(link), "Import SDRF", ("file", path));
        Assert.Equal("Success", Assert.IsType<EntryItem>((await FinishAsync(tasks)).Sections[0].Items[0]).Badges[0].Text);

        var report = await FinishAsync((await ChooseAsync(await RefreshAsync(link), "Validate SDRF", ("skipsOntology", true))).Presents!);
        Assert.Equal("Needs attention", Assert.Single(report.Badges).Text);
        Assert.Contains(report.Sections, section => section.Title.StartsWith("ms-proteomics", StringComparison.Ordinal) && section.Items.Count > 0);
        var finished = await RefreshAsync(tasks);
        Assert.Contains(finished.Sections[0].Items[0].Edits, option => option.Label == "View Report");
        await ChooseAsync(finished, "Clear Completed");
        Assert.Empty((await RefreshAsync(tasks)).Sections[0].Items);

        async Task<DetailPage> FinishAsync(RecordLink watched)
        {
            var page = await RefreshAsync(watched);
            while (watched is RecordLink.ServerTasks
                ? page.Sections[0].Items[0].Edits[^1].Label == "Cancel"
                : !page.Edits.Any())
            {
                await Task.Delay(500, backend.CancellationToken);
                page = await RefreshAsync(watched);
            }

            return page;
        }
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

    private async Task MetadataAsync()
    {
        foreach (var name in new[] { "characteristics[organism]", "characteristics[organism part]" })
        {
            await backend.PostAsync<CreateColumnTemplateRequest, MetadataColumnTemplateDto>(
                "column-templates/",
                new CreateColumnTemplateRequest { Name = name, ColumnName = name, ColumnType = "characteristics", DefaultValue = "unknown" });
        }

        await backend.PostAsync<CreateMetadataTableTemplateRequest, MetadataTableTemplateDto>(
            "metadata-table-templates/", new CreateMetadataTableTemplateRequest { Name = "Digest template" });
        await sync.SyncAllAsync();
        var job = Assert.IsType<RecordLink.Job>((await EditAsync(new RecordEdit.NewJob(), ("name", "Digest"))).Opens);
        await SendAsync();
        var create = SectionOf(await RefreshAsync(job), "Metadata Table").Edits.Single().Edit;
        var template = Assert.IsType<ChoiceField>((await FormAsync(create)).Fields[1]).Options
            .Single(option => option.Label == "Digest template (personal, 0 columns)");
        Assert.Null((await EditAsync(create, ("samples", 3.0), ("template", template.Id))).Opens);
        var link = Assert.IsType<RecordLink.MetadataTable>(Assert.IsType<LinkItem>(SectionOf(await RefreshAsync(job), "Metadata Table").Items[0]).Link);

        var add = SectionOf(await RefreshAsync(link), "Columns (0)").Edits.Single().Edit;
        var search = Assert.IsType<TextField>((await FormAsync(add)).Fields[0]).Search!;
        Assert.Equal(
            ["characteristics[organism part]", "characteristics[organism]"],
            (await search("organism", backend.CancellationToken)).Select(option => option.Value).Order(StringComparer.Ordinal));
        await EditAsync(add, ("column", "characteristics[organism]"));
        await EditAsync(add, ("column", "characteristics[organism part]"));
        var organism = await ColumnAsync("characteristics[organism]");
        Assert.Equal("unknown · all samples", organism.Text);
        var terms = Assert.IsType<TextField>((await FormAsync(organism.Edits[0].Edit)).Fields[0]).Search!;
        Assert.Empty(await terms("homo", backend.CancellationToken));
        await ChooseAsync(organism, "Edit Value", ("value", "homo sapiens"));
        Assert.Equal("Pending sync", Assert.Single(Column(await OpenAsync(link), "characteristics[organism]").Badges).Text);
        await SendAsync();
        await ChooseAsync(await ColumnAsync("characteristics[organism]"), "Column Settings", ("mandatory", true), ("staffOnly", true));
        organism = await ColumnAsync("characteristics[organism]");
        Assert.Equal(("homo sapiens · all samples", "Staff only"), (organism.Text, Assert.Single(organism.Badges).Text));

        await ChooseAsync(organism, "Edit Samples", ("samples", "1-3"), ("value", "mouse"));
        await SendAsync();
        await ChooseAsync(organism, "Edit Samples", ("samples", "2"), ("value", "rat"));
        await SendAsync();
        Assert.Equal("mouse · samples 1, 3\nrat · sample 2", (await ColumnAsync("characteristics[organism]")).Text);
        await ChooseAsync(organism, "Edit Samples", ("samples", "1-2"), ("value", "yeast"));
        await SendAsync();
        Assert.Equal("yeast · samples 1 to 2\nmouse · sample 3", (await ColumnAsync("characteristics[organism]")).Text);

        await SheetAsync(link);
        await ToolsAsync(link);
        await ColumnsAsync(link);
        await ShareAsync(link);
        await ChooseAsync(await RefreshAsync(link), "Remove Samples", ("samples", "2"));
        Assert.Equal("strain 1 · sample 1\nstrain 3 · sample 2", (await ColumnAsync("characteristics[organism]")).Text);
        await ChooseAsync(await RefreshAsync(link), "Edit Table", ("name", "Digest samples"), ("samples", 5.0), ("description", "Two pools"));
        await ChooseAsync(await RefreshAsync(link), "Edit Table", ("description", ""), ("locked", true));
        var page = await RefreshAsync(link);
        Assert.Equal(("Digest samples", "Locked"), (page.Title, Assert.Single(page.Badges).Text));
        Assert.Contains(new FieldItem("Samples", "5"), page.Sections[0].Items);
        Assert.DoesNotContain(page.Sections[0].Items, item => item is FieldItem { Label: "Description" });
        await ChooseAsync(page, "Edit Table", ("locked", false));
        var form = await FormAsync((await RefreshAsync(link)).Edits.Single(option => option.Label == "Edit Table").Edit);
        var values = form.CreateValues();
        values["samples"] = 1.0;
        var needed = await Assert.ThrowsAsync<ConfirmationNeededException>(() => form.SubmitAsync(values, backend.CancellationToken));
        values.ConfirmedTopic = needed.Topic;
        await form.SubmitAsync(values, backend.CancellationToken);
        Assert.Equal("strain 1", (await ColumnAsync("characteristics[organism]")).Text);
        await ChooseAsync(await ColumnAsync("characteristics[organism part]"), "Remove Column");
        Assert.Equal(
            ["characteristics[organism]", "comment[sdrf annotation tool]"],
            (await RefreshAsync(link)).Sections[1].Items.Cast<EntryItem>().Select(row => row.Title));

        async Task<EntryItem> ColumnAsync(string name) => Column(await RefreshAsync(link), name);

        static EntryItem Column(DetailPage page, string name) => page.Sections[1].Items.Cast<EntryItem>().Single(row => row.Detail.StartsWith($"{name} ·", StringComparison.Ordinal) || row.Title == name);
    }

    private async Task ColumnsAsync(RecordLink.MetadataTable link)
    {
        const string Part = "characteristics[organism part]";
        var before = (await RefreshAsync(link)).Sheet!;
        var path = Path.Combine(directory, "columns.tsv");
        await File.WriteAllTextAsync(path, $"comment[notes]\t{Part}\tunused\nfirst\tlung\tx\nfirst\tlung\tx\nlast\tskin\tx\n", backend.CancellationToken);
        var mapping = (await ChooseAsync(await RefreshAsync(link), "Override Columns from File", ("file", path), ("normalises", false))).Next!;
        var values = mapping.CreateValues();
        Assert.Equal(
            "3 rows in the file, 3 samples in the table. 3 of 3 file columns will be used, 2 as new columns.", mapping.Preview!(values).Summary);
        values["mapping"] = values.Mapping("mapping").With(2, new ColumnOverrideChoice.Ignore());
        var preview = (await mapping.SubmitAsync(values, backend.CancellationToken)).Next!;
        Assert.Equal(
            ["Columns to update (1)", $"{Part} Default: lung samples 3: skin", "Columns to add (1)", "comment[notes] Default: first"],
            preview.Preview!(preview.CreateValues()).Lines.Select(line => $"{line.Title} {line.Detail} {(line.Note.StartsWith("samples", StringComparison.Ordinal) ? line.Note : "")}".TrimEnd()));
        var report = (await preview.SubmitAsync(preview.CreateValues(), backend.CancellationToken)).Report!;
        Assert.StartsWith("1 updated, 1 added.", report.Message, StringComparison.Ordinal);
        var after = (await OpenAsync(link)).Sheet!;
        Assert.Equal(["lung", "lung", "skin"], after.Columns.Single(column => column.Title == Part).Cells.Select(cell => cell.Value));
        var notes = after.Columns.Single(column => column.Title == "comment[notes]");
        Assert.Equal(["first", "first", "last"], notes.Cells.Select(cell => cell.Value));

        Assert.True((await ChooseAsync(await RefreshAsync(link), "Reorder by Schema")).Refreshes);
        var ordered = (await OpenAsync(link)).Sheet!.Columns.Select(column => column.Title).ToList();
        Assert.Equal(before.Columns.Count + 1, ordered.Count);
        Assert.True(ordered.FindLastIndex(title => title.StartsWith("characteristics", StringComparison.Ordinal))
            < ordered.FindIndex(title => title.StartsWith("comment", StringComparison.Ordinal)));
        await EditAsync(new RecordEdit.RemoveMetadataColumn(notes.Id));
    }

    private async Task ShareAsync(RecordLink link)
    {
        var share = (await RefreshAsync(link)).Edits.Single(option => option.Label == "Share").Edit;
        var field = Assert.IsType<TableLinkField>(Assert.Single((await FormAsync(share)).Fields));
        Assert.Null(field.Link);
        var address = await field.Generate(backend.CancellationToken);
        Assert.Equal(address, Assert.IsType<TableLinkField>((await FormAsync(share)).Fields[0]).Link);
        var shared = await backend.GetAsync<MetadataTableDto>($"shared-tables/{address.Split('/')[^1]}/");
        Assert.Equal(Assert.IsType<RecordLink.MetadataTable>(link).ServerId, shared.Id);
        await field.Revoke(backend.CancellationToken);
        Assert.Null(Assert.IsType<TableLinkField>((await FormAsync(share)).Fields[0]).Link);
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

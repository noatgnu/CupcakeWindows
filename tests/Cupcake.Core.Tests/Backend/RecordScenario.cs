using Cupcake.Core.Browsing;
using Cupcake.Core.Browsing.Records;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Storage;
using Cupcake.Core.Sync;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Cupcake.Core.Tests.Backend;

public static class RecordScenario
{
    private const string Photo = "gel.jpg";
    private static readonly byte[] PhotoBytes = "not really a photo"u8.ToArray();

    public static async Task RunAsync(BackendContext backend)
    {
        var directory = Directory.CreateTempSubdirectory("cupcake-records-").FullName;
        try
        {
            await RunAsync(backend, directory);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(directory, recursive: true);
        }
    }

    private static async Task RunAsync(BackendContext backend, string directory)
    {
        await backend.SignInAsync();
        var made = await Made.CreateAsync(backend);
        var notebook = Notebook.Open(new LocalDataPaths(directory).StandaloneNotebook);
        var sync = new NotebookSync(backend.CreateSignedInClient(), notebook, connect: BackendContext.ConnectNeverAsync);
        await sync.SyncAllAsync();
        using (var context = notebook.CreateContext())
        {
            context.Add(new InstanceMetadata { CurrentUserId = made.UserId });
            await context.SaveChangesAsync(backend.CancellationToken);
        }

        var source = new BrowseSource(notebook, sync, () => false, TimeProvider.System);
        await SendPhotoAsync();

        var session = await OpenAsync(Link(context => context.Sessions, made.SessionId, id => new RecordLink.Session(id)));
        var step = session.Sections[0].Items.OfType<StepItem>().First();
        Assert.Equal(["Variation: On ice (2m)"], step.Variations.Select(line => line.Text));
        Assert.Equal(90, step.Timer?.Seconds);
        var booking = Assert.Single(session.Sections[0].Items.OfType<NoteItem>());
        Assert.StartsWith("Timer scope\n", booking.Text.PlainText, StringComparison.Ordinal);
        var folders = await OpenAsync(Link(context => context.Sessions, made.SessionId, id => new RecordLink.Session(id)), ("view", 2));
        var folder = Assert.IsType<LinkItem>(Assert.Single(folders.Sections[0].Items));
        Assert.Equal("Lane 1", Assert.IsType<NoteItem>(Assert.Single((await OpenAsync(folder.Link)).Sections[0].Items)).Text.PlainText);

        var protocol = await OpenAsync(Link(context => context.Protocols, made.ProtocolId, id => new RecordLink.Protocol(id)));
        Assert.Contains(new FieldItem("Complexity", "4"), protocol.Sections.SelectMany(section => section.Items));

        var job = await OpenAsync(Link(context => context.InstrumentJobs, made.JobId, id => new RecordLink.Job(id)));
        Assert.Equal("Timer scope", Assert.IsType<EntryItem>(Assert.Single(Items(job, "Bookings"))).Title);
        Assert.Equal("Queue is long", Assert.IsType<NoteItem>(Assert.Single(Items(job, "Notes"))).Text.PlainText);

        var instrument = await OpenAsync(new RecordLink.Instrument(made.InstrumentId));
        var log = Assert.IsType<LinkItem>(Assert.Single(Items(instrument, "Maintenance")));
        Assert.EndsWith("Changed lamp", log.Detail, StringComparison.Ordinal);
        Assert.Equal("Changed lamp", Assert.IsType<TextItem>(Assert.Single(Items(await OpenAsync(log.Link), "Description"))).Text.PlainText);
        Assert.Contains(instrument.Sections, section => section is { Title: "Support", EmptyMessage: "No support details." });

        var reagent = await OpenAsync(Link(context => context.StoredReagents, made.StoredReagentId, id => new RecordLink.StoredReagent(id)));
        Assert.Equal([new FieldItem("Low Stock", "On"), new FieldItem("Expiry", "Off")], Items(reagent, "Notifications"));

        foreach (var filter in Enum.GetValues<ProtocolFilter>())
        {
            Assert.Equal(
                filter == ProtocolFilter.Mine,
                (await sync.Records.ProtocolIdsAsync(filter, backend.CancellationToken)).Contains(made.ProtocolId));
        }

        await sync.Records.FavouritesAsync(new FavouriteOwner.User(made.UserId), "organism", backend.CancellationToken);
        await sync.Records.FavouritesAsync(new FavouriteOwner.Everyone(), cancellationToken: backend.CancellationToken);
        using (var context = notebook.CreateContext())
        {
            Assert.Equal(made.UserId, context.FavouriteMetadataOptions.Single(row => row.ServerId == made.FavouriteId).UserId);
        }

        var notifications = new NotificationBrowser(source);
        var alerts = await notifications.ListAsync(new BrowseQuery(), backend.CancellationToken);
        Assert.Contains(alerts.Rows, row => row is { IsUnread: true, Link: RecordLink.Instrument(var id) } && id == made.InstrumentId);
        await notifications.MarkAllReadAsync(backend.CancellationToken);
        alerts = await notifications.ListAsync(new BrowseQuery { Refetches = true }, backend.CancellationToken);
        Assert.DoesNotContain(alerts.Rows, row => row.IsUnread);
        Assert.Equal(0, sync.Notifications.UnreadCount);

        async Task SendPhotoAsync()
        {
            var sessionId = Link(context => context.Sessions, made.SessionId, id => new RecordLink.Session(id)).ClientId;
            var note = new CachedSessionAnnotation
            {
                SessionClientId = sessionId, AnnotationText = "Gel", AnnotationType = "image", PendingFileName = Photo,
            };
            Directory.CreateDirectory(notebook.Paths.AttachmentsDirectory);
            await File.WriteAllBytesAsync(Path.Combine(notebook.Paths.AttachmentsDirectory, Photo), PhotoBytes, backend.CancellationToken);
            using (var context = notebook.CreateContext())
            {
                context.Add(note);
                await context.EnqueueAsync(OutboxOperationType.CreateSessionImageAnnotation, note.ClientId, backend.CancellationToken);
                await context.SaveChangesAsync(backend.CancellationToken);
            }

            await sync.ReplayOutboxAsync();
            Assert.Empty(await sync.Changes.ListAsync(backend.CancellationToken));
            var file = await sync.Records.NoteFileAsync(NoteKind.Session, note.ClientId, backend.CancellationToken);
            Assert.StartsWith(notebook.Paths.MediaDirectory, file, StringComparison.Ordinal);
            Assert.Equal(PhotoBytes, await File.ReadAllBytesAsync(file, backend.CancellationToken));
        }

        TLink Link<TRow, TLink>(Func<NotebookContext, DbSet<TRow>> rows, long serverId, Func<Guid, TLink> create)
            where TRow : class, IServerLinked
        {
            using var context = notebook.CreateContext();
            return create(rows(context).Single(row => row.ServerId == serverId).ClientId);
        }

        async Task<DetailPage> OpenAsync(RecordLink link, params (string Key, int Value)[] choices)
        {
            var selected = new DetailChoices();
            foreach (var (key, value) in choices)
            {
                selected[key] = value;
            }

            var page = RecordPage.For(source, link);
            await page.RefreshAsync(selected, includesNotes: false, backend.CancellationToken);
            return Assert.IsType<DetailPage>(await page.LoadAsync(selected, backend.CancellationToken));
        }
    }

    private static RowList<DetailItem> Items(DetailPage page, string title) => page.Sections.Single(section => section.Title == title).Items;

    private sealed record Made(
        long UserId,
        long ProtocolId,
        long SessionId,
        long InstrumentId,
        long JobId,
        long StoredReagentId,
        long FavouriteId)
    {
        public static async Task<Made> CreateAsync(BackendContext backend)
        {
            var protocol = await backend.PostAsync<CreateProtocolRequest, ProtocolDto>(
                "protocols/", new CreateProtocolRequest { ProtocolTitle = "Imaging", Enabled = true });
            var userId = protocol.Owner!.Value;
            var section = await backend.PostAsync<CreateProtocolSectionRequest, SavedProtocolSectionDto>(
                "sections/", new CreateProtocolSectionRequest { Protocol = protocol.Id, SectionDescription = "Mount", Order = 0 });
            var step = await backend.PostAsync<CreateProtocolStepRequest, ProtocolStepDto>(
                "steps/",
                new CreateProtocolStepRequest { Protocol = protocol.Id, StepSection = section.Id, StepDescription = "Place slide", Order = 0 });
            await backend.PostAsync<RateProtocolRequest, ProtocolRatingDto>(
                "ratings/", new RateProtocolRequest { Protocol = protocol.Id, ComplexityRating = 4, DurationRating = 2 });
            var session = await backend.PostAsync<CreateSessionRequest, SessionDto>(
                "sessions/", new CreateSessionRequest { Name = "Slides", Protocols = [protocol.Id] });
            await backend.PostAsync<CreateTimeKeeperRequest, TimeKeeperDto>(
                "time-keepers/", new CreateTimeKeeperRequest { Session = session.Id, Step = step.Id, CurrentDuration = 90, OriginalDuration = 90 });
            await backend.PostAsync<CreateStepVariationRequest, StepVariationDto>(
                "step-variations/",
                new CreateStepVariationRequest { Step = step.Id, Session = session.Id, VariationDescription = "On ice", VariationDuration = 120 });
            var folder = await backend.PostAsync<CreateAnnotationFolderRequest, AnnotationFolderDto>(
                "annotation-folders/", new CreateAnnotationFolderRequest { FolderName = "Gels" });
            await backend.PostAsync<AttachSessionAnnotationFolderRequest, SessionAnnotationFolderDto>(
                "session-annotation-folders/", new AttachSessionAnnotationFolderRequest { Session = session.Id, Folder = folder.Id });
            await backend.PostAsync<CreateFolderAnnotationRequest, AnnotationSummaryDto>(
                "annotations/", new CreateFolderAnnotationRequest { Annotation = "Lane 1", Folder = folder.Id });

            var instrument = await backend.PostAsync<CreateInstrumentRequest, InstrumentDto>(
                "instruments/",
                new CreateInstrumentRequest { InstrumentName = "Timer scope", Enabled = true, AcceptsBookings = true, AllowOverlappingBookings = true });
            await backend.PostAsync<CreateMaintenanceLogRequest, MaintenanceLogDto>(
                "maintenance-logs/",
                new CreateMaintenanceLogRequest
                {
                    Instrument = instrument.Id, MaintenanceType = "routine", Status = "completed", MaintenanceDate = "2027-01-05T09:00:00Z",
                    MaintenanceDescription = "Changed lamp",
                });
            var usage = await backend.PostAsync<CreateInstrumentUsageRequest, InstrumentUsageDto>(
                "instrument-usage/",
                new CreateInstrumentUsageRequest
                {
                    Instrument = instrument.Id, TimeStarted = "2027-02-01T09:00:00Z", TimeEnded = "2027-02-01T10:00:00Z", Description = "Slides",
                    Maintenance = false,
                });
            var stepNote = await backend.PostAsync<CreateStepAnnotationRequest, StepAnnotationDto>(
                "step-annotations/", new CreateStepAnnotationRequest { Session = session.Id, Step = step.Id, AnnotationData = Booking() });
            await backend.PostAsync<CreateInstrumentUsageStepAnnotationRequest, InstrumentUsageStepAnnotationDto>(
                "instrument-usage-step-annotations/",
                new CreateInstrumentUsageStepAnnotationRequest { StepAnnotation = stepNote.Id, InstrumentUsage = usage.Id });

            var job = await backend.PostAsync<CreateInstrumentJobRequest, InstrumentJobDto>(
                "instrument-jobs/", new CreateInstrumentJobRequest { JobName = "Slides" });
            var jobNote = await backend.PostAsync<CreateInstrumentJobAnnotationRequest, InstrumentJobAnnotationDto>(
                "instrument-job-annotations/",
                new CreateInstrumentJobAnnotationRequest { InstrumentJob = job.Id, AnnotationData = Booking(), Role = "user" });
            await backend.PostAsync<CreateInstrumentUsageJobAnnotationRequest, InstrumentUsageJobAnnotationDto>(
                "instrument-usage-job-annotations/",
                new CreateInstrumentUsageJobAnnotationRequest { InstrumentJobAnnotation = jobNote.Id, InstrumentUsage = usage.Id });
            await backend.PostAsync<CreateInstrumentJobNoteRequest, InstrumentJobAnnotationDto>(
                "instrument-job-annotations/",
                new CreateInstrumentJobNoteRequest { InstrumentJob = job.Id, AnnotationData = new AnnotationDataRequest { Annotation = "Queue is long" } });

            var storage = await backend.PostAsync<CreateStorageObjectRequest, StorageObjectDto>(
                "storage-objects/", new CreateStorageObjectRequest { ObjectName = "Slide box", ObjectType = "box" });
            var reagent = await backend.PostAsync<CreateReagentRequest, ReagentDto>(
                "reagents/", new CreateReagentRequest { Name = "Mounting medium", Unit = "mL" });
            var stored = await backend.PostAsync<CreateStoredReagentRequest, StoredReagentDto>(
                "stored-reagents/", new CreateStoredReagentRequest { Reagent = reagent.Id, StorageObject = storage.Id, Quantity = 10 });
            await backend.PostAsync<CreateReagentSubscriptionRequest, ReagentSubscriptionDto>(
                "reagent-subscriptions/",
                new CreateReagentSubscriptionRequest { User = userId, StoredReagent = stored.Id, NotifyOnLowStock = true, NotifyOnExpiry = false });
            var favourite = await backend.PostAsync<CreateFavouriteMetadataOptionRequest, FavouriteMetadataOptionDto>(
                "favourite-options/",
                new CreateFavouriteMetadataOptionRequest { Name = "organism", Type = "characteristics", Value = "homo sapiens", User = userId });
            return new Made(userId, protocol.Id, session.Id, instrument.Id, job.Id, stored.Id, favourite.Id);
        }

        private static AnnotationDataRequest Booking() => new() { AnnotationType = "booking", Annotation = "Booking" };
    }
}

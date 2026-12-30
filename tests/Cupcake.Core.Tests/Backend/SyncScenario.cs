using System.Text;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Storage;
using Cupcake.Core.Sync;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Cupcake.Core.Tests.Backend;

public static class SyncScenario
{
    private const string Sdrf =
        "source name\tcharacteristics[organism]\tassay name\nsample 1\thomo sapiens\trun 1\nsample 2\thomo sapiens\trun 2\n";

    public static async Task RunAsync(BackendContext backend)
    {
        var directory = Directory.CreateTempSubdirectory("cupcake-sync-").FullName;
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
        var freezer = await backend.PostAsync<CreateStorageObjectRequest, StorageObjectDto>(
            "storage-objects/", new CreateStorageObjectRequest { ObjectName = "Freezer B", ObjectType = "freezer" });
        var instrument = await backend.PostAsync<CreateInstrumentRequest, InstrumentDto>(
            "instruments/",
            new CreateInstrumentRequest { InstrumentName = "Astral", Enabled = true, AcceptsBookings = true, AllowOverlappingBookings = true });
        var group = await backend.PostAsync<CreateLabGroupRequest, LabGroupDto>(
            "lab-groups/", new CreateLabGroupRequest { Name = "Signalling", AllowMemberInvites = true, AllowProcessJobs = true });

        var used = new HashSet<OutboxOperationType>();
        var notebook = Notebook.Open(new LocalDataPaths(Path.Combine(directory, "first")).StandaloneNotebook);
        var attached = new List<AttachSdrfEvent>();
        var sync = new NotebookSync(backend.CreateSignedInClient(), notebook, attachEvent =>
        {
            attached.Add(attachEvent);
            return Task.FromResult<AttachSdrfReupload?>(null);
        });

        var rows = new Rows(freezer.Id, instrument.Id);
        using (var context = notebook.CreateContext())
        {
            await rows.CreateAsync(context, notebook.Paths, backend.CancellationToken);
            await context.SaveChangesAsync(backend.CancellationToken);
        }

        await ReplayAsync();
        Assert.Empty(Directory.GetFiles(notebook.Paths.AttachmentsDirectory));
        var succeeded = Assert.IsType<AttachSdrfEvent.Succeeded>(Assert.Single(attached));
        Assert.Contains(succeeded.Columns, column => column.Name == "characteristics[organism]");

        await sync.SyncAllAsync();
        Assert.Equal(0, sync.Notifications.UnreadCount);
        using (var context = notebook.CreateContext())
        {
            await rows.ChangeAsync(context, group.Id, succeeded.TableServerId, backend.CancellationToken);
            await context.SaveChangesAsync(backend.CancellationToken);
        }

        await ReplayAsync();
        Assert.Equal(Enum.GetValues<OutboxOperationType>(), used.Order());

        var second = Notebook.Open(new LocalDataPaths(Path.Combine(directory, "second")).StandaloneNotebook);
        await new NotebookSync(backend.CreateSignedInClient(), second).SyncAllAsync();
        using var pulled = second.CreateContext();
        rows.AssertPulled(pulled, group.Id);

        async Task ReplayAsync()
        {
            used.UnionWith((await sync.Changes.ListAsync(backend.CancellationToken)).Select(entry => entry.OperationType));
            await sync.ReplayOutboxAsync();
            Assert.Empty((await sync.Changes.ListAsync(backend.CancellationToken))
                .Select(entry => $"{entry.OperationType} {entry.Status}: {entry.LastError}"));
        }
    }

    private sealed class Rows(long freezerId, long instrumentId)
    {
        private readonly CachedProtocol protocol = new() { ProtocolTitle = "Lysis", Enabled = true };
        private readonly CachedProject project = new() { ProjectName = "Kinases" };
        private readonly CachedReagent reagent = new() { Name = "Urea", Unit = "g" };
        private readonly CachedReagent buffer = new() { Name = "Tris", Unit = "mL" };
        private readonly CachedInstrumentJob job = new() { JobName = "Time course" };
        private readonly CachedFavouriteMetadataOption favourite = new() { Name = "organism", Type = "characteristics", Value = "homo sapiens" };
        private readonly CachedTranscriptionTerm term = new() { Text = "Rab10", SpokenForm = "rab ten" };
        private readonly List<Guid> stepNotes = [];
        private readonly List<Guid> sessionNotes = [];
        private readonly List<Guid> jobNotes = [];
        private CachedStoredReagent stored = null!;
        private CachedStoredReagent emptied = null!;
        private CachedTimeKeeper timer = null!;

        public async Task CreateAsync(NotebookContext context, NotebookPaths paths, CancellationToken cancellationToken)
        {
            Directory.CreateDirectory(paths.AttachmentsDirectory);
            var section = new CachedProtocolSection { Order = 0, SectionDescription = "Setup", ProtocolClientId = protocol.ClientId };
            var step = new CachedProtocolStep
            {
                Order = 0,
                StepDescription = "Add %1.quantity% %1.unit% %1.name%",
                StepDuration = 60,
                SectionClientId = section.ClientId,
            };
            var session = new CachedSession { Name = "Run 7", Enabled = true, Status = "draft", ProtocolClientIds = [protocol.ClientId] };
            await AddAsync(protocol, OutboxOperationType.CreateProtocol);
            await AddAsync(section, OutboxOperationType.CreateSection);
            await AddAsync(step, OutboxOperationType.CreateStep);
            await AddAsync(session, OutboxOperationType.CreateSession);
            context.AddRange(reagent, buffer);
            await AddAsync(
                new CachedStepReagent { StepClientId = step.ClientId, ReagentClientId = reagent.ClientId, Quantity = 4.2 },
                OutboxOperationType.CreateStepReagent);

            await AddStepNoteAsync("text", OutboxOperationType.CreateTextAnnotation, null);
            await AddStepNoteAsync("audio", OutboxOperationType.CreateStepAudioAnnotation, "step.m4a", "Spin it down");
            await AddStepNoteAsync("image", OutboxOperationType.CreateStepImageAnnotation, "step.jpg");
            await AddStepNoteAsync("video", OutboxOperationType.CreateStepVideoAnnotation, "step.mp4");
            await AddStepNoteAsync("sketch", OutboxOperationType.CreateStepSketchAnnotation, "step.json");
            await AddSessionNoteAsync("text", OutboxOperationType.CreateSessionTextAnnotation, null);
            await AddSessionNoteAsync("audio", OutboxOperationType.CreateSessionAudioAnnotation, "session.m4a", "Pellet is small");
            await AddSessionNoteAsync("image", OutboxOperationType.CreateSessionImageAnnotation, "session.jpg");
            await AddSessionNoteAsync("video", OutboxOperationType.CreateSessionVideoAnnotation, "session.mp4");
            await AddSessionNoteAsync("sketch", OutboxOperationType.CreateSessionSketchAnnotation, "session.json");
            await SessionAnnotationMetadata.RecordValueAsync(context, sessionNotes[0], "pH", "7.4", cancellationToken);
            await context.EnqueueAsync(new SetSessionAnnotationMetadataValuePayload("pH", "7.4"), sessionNotes[0], cancellationToken);

            timer = new CachedTimeKeeper
            {
                SessionClientId = session.ClientId,
                StepClientId = step.ClientId,
                CurrentDuration = 60,
                OriginalDuration = 60,
            };
            context.Add(timer);
            foreach (var action in Enum.GetValues<TimeKeeperAction>())
            {
                await context.EnqueueAsync(new TimeKeeperActionPayload(action), timer.ClientId, cancellationToken);
            }

            stored = new CachedStoredReagent
            {
                ReagentClientId = reagent.ClientId,
                StorageObjectServerId = freezerId,
                Quantity = 500,
                CurrentQuantity = 500,
                MolecularWeight = 60.06,
            };
            emptied = new CachedStoredReagent
            {
                ReagentClientId = buffer.ClientId,
                StorageObjectServerId = freezerId,
                Quantity = 10,
                CurrentQuantity = 10,
            };
            await AddAsync(stored, OutboxOperationType.CreateStoredReagent);
            await AddAsync(emptied, OutboxOperationType.CreateStoredReagent);
            await AddAsync(
                new CachedReagentAction { StoredReagentClientId = stored.ClientId, ActionType = "reserve", Quantity = 20 },
                OutboxOperationType.CreateReagentAction);
            await AddAsync(
                new CachedInstrumentUsage
                {
                    InstrumentServerId = instrumentId,
                    InstrumentName = "Astral",
                    TimeStarted = "2027-02-01T09:00:00Z",
                    TimeEnded = "2027-02-01T10:00:00Z",
                    UsageDescription = "Kinase run",
                    Approved = false,
                    Maintenance = false,
                },
                OutboxOperationType.CreateInstrumentUsage);
            await AddAsync(project, OutboxOperationType.CreateProject);
            job.ProjectClientId = project.ClientId;
            await AddAsync(job, OutboxOperationType.CreateInstrumentJob);
            await AddJobNoteAsync("text", OutboxOperationType.CreateInstrumentJobTextNote, null);
            await AddJobNoteAsync("audio", OutboxOperationType.CreateInstrumentJobFileNote, "job.m4a", "Queue is long");
            await AddJobNoteAsync("image", OutboxOperationType.CreateInstrumentJobFileNote, "job.jpg");
            await context.EnqueueAttachAsync(
                new AttachLocalSdrfToJobPayload
                {
                    DocumentId = "document-1",
                    FileName = "samples.sdrf.tsv",
                    JobClientId = job.ClientId,
                    JobName = "Time course",
                    TsvSnapshot = Sdrf,
                    SnapshotVersion = 1,
                    SampleCount = 2,
                },
                cancellationToken);
            await AddAsync(favourite, OutboxOperationType.CreateFavouriteMetadataOption);
            await AddAsync(term, OutboxOperationType.CreateTranscriptionTerm);

            async Task AddAsync<TRow>(TRow row, OutboxOperationType operation)
                where TRow : class, IServerLinked
            {
                context.Add(row);
                await context.EnqueueAsync(operation, row.ClientId, cancellationToken);
            }

            Task AddStepNoteAsync(string type, OutboxOperationType operation, string? file, string? transcription = null)
            {
                var note = new CachedStepAnnotation
                {
                    SessionClientId = session.ClientId,
                    StepClientId = step.ClientId,
                    AnnotationText = $"Step {type}",
                    AnnotationType = type,
                    PendingFileName = WriteFile(file),
                    Transcription = transcription,
                };
                stepNotes.Add(note.ClientId);
                return AddAsync(note, operation);
            }

            Task AddSessionNoteAsync(string type, OutboxOperationType operation, string? file, string? transcription = null)
            {
                var note = new CachedSessionAnnotation
                {
                    SessionClientId = session.ClientId,
                    AnnotationText = $"Session {type}",
                    AnnotationType = type,
                    PendingFileName = WriteFile(file),
                    Transcription = transcription,
                };
                sessionNotes.Add(note.ClientId);
                return AddAsync(note, operation);
            }

            Task AddJobNoteAsync(string type, OutboxOperationType operation, string? file, string? transcription = null)
            {
                var note = new CachedInstrumentJobNote
                {
                    InstrumentJobClientId = job.ClientId,
                    AnnotationText = $"Job {type}",
                    AnnotationType = type,
                    PendingFileName = WriteFile(file),
                    Transcription = transcription,
                };
                jobNotes.Add(note.ClientId);
                return AddAsync(note, operation);
            }

            string? WriteFile(string? name)
            {
                if (name is not null)
                {
                    File.WriteAllBytes(Path.Combine(paths.AttachmentsDirectory, name), Encoding.UTF8.GetBytes($"{{\"content\": \"{name}\"}}"));
                }

                return name;
            }
        }

        public async Task ChangeAsync(NotebookContext context, long groupId, long tableId, CancellationToken cancellationToken)
        {
            var edited = await context.StoredReagents.SingleAsync(row => row.ClientId == stored.ClientId, cancellationToken);
            Assert.Equal(480, edited.CurrentQuantity);
            edited.Notes = "Keep dry";
            edited.Barcode = "UREA-1";
            await context.EnqueueAsync(OutboxOperationType.UpdateStoredReagent, edited.ClientId, cancellationToken);
            var removed = await context.StoredReagents.SingleAsync(row => row.ClientId == emptied.ClientId, cancellationToken);
            await context.EnqueueAsync(new DeleteStoredReagentPayload(removed.ServerId!.Value), removed.ClientId, cancellationToken);
            var place = await context.StorageObjects.SingleAsync(row => row.ServerId == freezerId, cancellationToken);
            place.AccessLabGroups = [groupId];
            await context.EnqueueAsync(new UpdateStorageObjectAccessPayload(freezerId), Guid.NewGuid(), cancellationToken);

            var option = await context.FavouriteMetadataOptions.SingleAsync(row => row.ClientId == favourite.ClientId, cancellationToken);
            option.PendingDeletion = true;
            await context.EnqueueAsync(new DeleteFavouriteMetadataOptionPayload(option.ServerId!.Value), option.ClientId, cancellationToken);
            var word = await context.TranscriptionTerms.SingleAsync(row => row.ClientId == term.ClientId, cancellationToken);
            word.SpokenForm = "rab 10";
            word.PendingUpdate = true;
            await context.EnqueueAsync(OutboxOperationType.UpdateTranscriptionTerm, word.ClientId, cancellationToken);
            await context.EnqueueAsync(
                new DeleteTranscriptionTermPayload(word.ServerId!.Value), Guid.NewGuid(), cancellationToken);

            await EditTranscriptAsync<CachedStepAnnotation>(
                stepNotes[1], row => row.Transcription = "Spin twice", OutboxOperationType.UpdateStepAnnotationTranscription);
            await EditTranscriptAsync<CachedSessionAnnotation>(
                sessionNotes[1], row => row.Transcription = "Pellet is fine", OutboxOperationType.UpdateSessionAnnotationTranscription);
            await EditTranscriptAsync<CachedInstrumentJobNote>(
                jobNotes[1], row => row.Transcription = "Queue is short", OutboxOperationType.UpdateInstrumentJobNoteTranscription);
            await context.EnqueueAsync(OutboxOperationType.RequestStepAnnotationTranscription, stepNotes[3], cancellationToken);
            await context.EnqueueAsync(OutboxOperationType.RequestSessionAnnotationTranscription, sessionNotes[3], cancellationToken);
            await context.EnqueueAsync(OutboxOperationType.RequestInstrumentJobNoteTranscription, jobNotes[1], cancellationToken);
            await SessionAnnotationMetadata.RecordValueAsync(context, sessionNotes[0], "pH", "7.6", cancellationToken);
            await context.EnqueueAsync(new SetSessionAnnotationMetadataValuePayload("pH", "7.6"), sessionNotes[0], cancellationToken);

            var organism = await context.MetadataColumns.SingleAsync(
                row => row.MetadataTableServerId == tableId && row.Name == "characteristics[organism]", cancellationToken);
            await context.EnqueueColumnValueAsync(
                new UpdateMetadataColumnValuePayload(
                    organism.ServerId, tableId, "mus musculus", null, ColumnValueUpdateType.Default, organism.UpdatedAt),
                cancellationToken);
            await context.EnqueueSampleValuesAsync(
                new BulkUpdateMetadataColumnValuesPayload(
                    organism.ServerId, tableId, [new SampleValue(2, "bos taurus")], organism.UpdatedAt),
                cancellationToken);
            context.Add(new CachedMetadataColumn
            {
                ServerId = -50,
                MetadataTableServerId = tableId,
                Name = "characteristics[disease]",
                Type = "characteristics",
            });
            await context.EnqueueAsync(
                new AddMetadataColumnPayload(tableId, "characteristics[disease]", "characteristics", LocalColumnServerId: -50),
                Guid.NewGuid(),
                cancellationToken);
            await context.EnqueueColumnValueAsync(
                new UpdateMetadataColumnValuePayload(-50, tableId, "normal"), cancellationToken);

            async Task EditTranscriptAsync<TRow>(Guid id, Action<TRow> edit, OutboxOperationType operation)
                where TRow : class, IServerLinked
            {
                edit(await context.Set<TRow>().SingleAsync(row => row.ClientId == id, cancellationToken));
                await context.EnqueueAsync(operation, id, cancellationToken);
            }
        }

        public void AssertPulled(NotebookContext context, long groupId)
        {
            var title = context.Protocols.Include(row => row.Sections).ThenInclude(row => row.Steps).OrderBy(row => row.ServerId).Last(row => row.ProtocolTitle == "Lysis");
            var step = Assert.Single(Assert.Single(title.Sections).Steps);
            Assert.Equal(60, step.StepDuration);
            var session = context.Sessions.OrderBy(row => row.ServerId).Last(row => row.Name == "Run 7");
            Assert.Equal([title.ClientId], session.ProtocolClientIds);
            Assert.Equal(4.2, context.StepReagents.Single(row => row.StepClientId == step.ClientId).Quantity);
            var notes = context.StepAnnotations.Where(row => row.SessionClientId == session.ClientId).ToList();
            Assert.Equal(["audio", "image", "sketch", "text", "video"], notes.Select(row => row.AnnotationType).Order());
            Assert.Equal("Spin twice", notes.Single(row => row.AnnotationType == "audio").Transcription);
            var sessionRows = context.SessionAnnotations.Where(row => row.SessionClientId == session.ClientId).ToList();
            Assert.Equal(["audio", "image", "sketch", "text", "video"], sessionRows.Select(row => row.AnnotationType).Order());
            Assert.Equal("Pellet is fine", sessionRows.Single(row => row.AnnotationType == "audio").Transcription);
            var textNote = sessionRows.Single(row => row.AnnotationType == "text").ClientId;
            var values = context.SessionAnnotationMetadataLinks.Single(row => row.SessionAnnotationClientId == textNote);
            Assert.Equal("7.6", context.MetadataColumns.Single(row => row.MetadataTableServerId == values.MetadataTableServerId && row.Name == "pH").Value);
            var saved = context.StoredReagents.OrderBy(row => row.ServerId).Last(row => row.Barcode == "UREA-1");
            Assert.Equal(("Keep dry", 480, 60.06), (saved.Notes, saved.CurrentQuantity, saved.MolecularWeight));
            Assert.False(context.StoredReagents.Any(row => row.ReagentName == "Tris"));
            Assert.Equal(20, context.ReagentActions.Single(row => row.StoredReagentClientId == saved.ClientId).Quantity);
            Assert.Equal([groupId], context.StorageObjects.Single(row => row.ServerId == freezerId).AccessLabGroups);
            Assert.Equal("Kinase run", context.InstrumentUsages.Single(row => row.InstrumentServerId == instrumentId).UsageDescription);
            var kinases = context.Projects.OrderBy(row => row.ServerId).Last(row => row.ProjectName == "Kinases");
            var course = context.InstrumentJobs.OrderBy(row => row.ServerId).Last(row => row.JobName == "Time course");
            Assert.Equal(kinases.ClientId, course.ProjectClientId);
            Assert.NotNull(course.MetadataTableServerId);
            Assert.Contains(context.LabGroups, row => row.ServerId == groupId);
            Assert.False(context.TranscriptionTerms.Any());
        }
    }
}

using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Cupcake.Core.Tests.Sync;

public sealed class NotebookImportTests : IDisposable
{
    private readonly SyncHarness harness = new();
    private readonly Notebook offline;

    public NotebookImportTests()
    {
        offline = harness.Open("offline");
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose() => harness.Dispose();

    [Fact]
    public async Task OfflineWorkIsCopiedOnceInAnOrderTheServerAccepts()
    {
        var protocol = new CachedProtocol { ProtocolTitle = "Lysis", Enabled = true };
        var section = new CachedProtocolSection { Order = 0, ProtocolClientId = protocol.ClientId };
        var step = new CachedProtocolStep { Order = 0, StepDescription = "Mix", SectionClientId = section.ClientId };
        var session = new CachedSession { Enabled = true, Status = "draft", ProtocolClientIds = [protocol.ClientId] };
        var reagent = new CachedReagent { Name = "Urea", Unit = "g" };
        var stored = new CachedStoredReagent { ReagentClientId = reagent.ClientId, Quantity = 5, CurrentQuantity = 5 };
        var project = new CachedProject { ProjectName = "Kinases" };
        var job = new CachedInstrumentJob { ProjectClientId = project.ClientId };
        var text = new CachedSessionAnnotation { SessionClientId = session.ClientId, AnnotationText = "pH" };
        var photo = new CachedStepAnnotation
        {
            SessionClientId = session.ClientId,
            StepClientId = step.ClientId,
            AnnotationText = "",
            AnnotationType = "image",
            PendingFileName = "gel.jpg",
        };
        Directory.CreateDirectory(offline.Paths.AttachmentsDirectory);
        await File.WriteAllTextAsync(Path.Combine(offline.Paths.AttachmentsDirectory, "gel.jpg"), "gel", Cancellation);
        using (var context = offline.CreateContext())
        {
            context.AddRange(
                protocol, section, step, session, reagent, stored, project, job, text, photo,
                new CachedStepReagent { StepClientId = step.ClientId, ReagentClientId = reagent.ClientId, Quantity = 1 },
                new CachedInstrumentJobNote { InstrumentJobClientId = job.ClientId, AnnotationText = "Hi" },
                new CachedReagentAction { StoredReagentClientId = stored.ClientId, ActionType = "add", Quantity = 1 },
                new CachedTranscriptionTerm { Text = "Rab10" },
                new CachedFavouriteMetadataOption { Name = "organism", Type = "characteristics" },
                new CachedInstrumentUsage
                {
                    InstrumentServerId = 1,
                    InstrumentName = "Astral",
                    UsageDescription = "",
                    Approved = false,
                    Maintenance = false,
                });
            await SessionAnnotationMetadata.RecordValueAsync(context, text.ClientId, "pH", "7.4", Cancellation);
            await context.SaveChangesAsync(Cancellation);
        }

        var import = new NotebookImport(offline, harness.Notebook);
        Assert.Equal(15, await import.CountAsync(Cancellation));
        await import.ImportAsync(Cancellation);

        Assert.Equal(
            [
                OutboxOperationType.CreateProtocol,
                OutboxOperationType.CreateSection,
                OutboxOperationType.CreateStep,
                OutboxOperationType.CreateSession,
                OutboxOperationType.CreateStepReagent,
                OutboxOperationType.CreateStepImageAnnotation,
                OutboxOperationType.CreateSessionTextAnnotation,
                OutboxOperationType.SetSessionAnnotationMetadataValue,
                OutboxOperationType.CreateProject,
                OutboxOperationType.CreateInstrumentJob,
                OutboxOperationType.CreateInstrumentJobTextNote,
                OutboxOperationType.CreateStoredReagent,
                OutboxOperationType.CreateReagentAction,
                OutboxOperationType.CreateInstrumentUsage,
                OutboxOperationType.CreateFavouriteMetadataOption,
                OutboxOperationType.CreateTranscriptionTerm,
            ],
            (await harness.EntriesAsync()).Select(entry => entry.OperationType));
        Assert.Equal("Urea", (await harness.RowAsync<CachedReagent>(reagent.ClientId)).Name);
        Assert.Equal("7.4", await harness.ReadAsync(context => context.MetadataColumns.Select(column => column.Value).SingleAsync(Cancellation)));
        Assert.True(File.Exists(Path.Combine(harness.Notebook.Paths.AttachmentsDirectory, "gel.jpg")));
        Assert.True(File.Exists(Path.Combine(offline.Paths.AttachmentsDirectory, "gel.jpg")));
        Assert.Equal(0, await import.CountAsync(Cancellation));
        Assert.Equal(0, await new NotebookImport(offline, harness.Open("other")).CountAsync(Cancellation));
    }

    [Fact]
    public async Task WorkWhoseParentWentToAnotherServerIsNotOfferedHere()
    {
        var protocol = new CachedProtocol { ProtocolTitle = "Lysis", Enabled = true };
        using var context = offline.CreateContext();
        context.Add(protocol);
        await context.SaveChangesAsync(Cancellation);
        await new NotebookImport(offline, harness.Notebook).ImportAsync(Cancellation);
        context.Add(new CachedProtocolSection { Order = 0, ProtocolClientId = protocol.ClientId });
        await context.SaveChangesAsync(Cancellation);

        Assert.Equal(1, await new NotebookImport(offline, harness.Notebook).CountAsync(Cancellation));
        Assert.Equal(0, await new NotebookImport(offline, harness.Open("other")).CountAsync(Cancellation));
    }

    [Fact]
    public async Task AnInterruptedImportDoesNotQueueAnythingTwice()
    {
        using (var context = offline.CreateContext())
        {
            context.Add(new CachedProject { ProjectName = "Kinases" });
            await context.SaveChangesAsync(Cancellation);
        }

        await new NotebookImport(offline, harness.Notebook).ImportAsync(Cancellation);
        using (var context = offline.CreateContext())
        {
            await context.ImportedRecords.ExecuteDeleteAsync(Cancellation);
        }

        await new NotebookImport(offline, harness.Notebook).ImportAsync(Cancellation);

        Assert.Single(await harness.EntriesAsync());
    }
}

using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Xunit;

namespace Cupcake.Core.Tests.Sync;

public sealed class OutboxPayloadTests
{
    [Fact]
    public void PayloadsUseTheNamesTheMacAppWrites()
    {
        Assert.Equal("""{"serverID":4}""", OutboxPayload.Write(new DeleteStoredReagentPayload(4)));
        Assert.Equal("""{"action":"start"}""", OutboxPayload.Write(new TimeKeeperActionPayload(TimeKeeperAction.Start)));
        Assert.Equal(
            """{"columnServerID":5,"tableServerID":2,"updates":[{"sampleIndex":1,"value":"α"}]}""",
            OutboxPayload.Write(new BulkUpdateMetadataColumnValuesPayload(5, 2, [new SampleValue(1, "α")])));
    }

    [Fact]
    public void AColumnEditWithoutItsTableIsStillReadable()
    {
        var entry = new OutboxEntry
        {
            OperationType = OutboxOperationType.UpdateMetadataColumnValue,
            PayloadJson = """{"columnServerID":5,"value":"human"}""",
            RelatedClientId = Guid.Empty,
        };

        Assert.Equal(new UpdateMetadataColumnValuePayload(5, null, "human"), OutboxPayload.Read<UpdateMetadataColumnValuePayload>(entry));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("null")]
    public void AnUnreadablePayloadIsReportedInPlainWords(string json)
    {
        var entry = new OutboxEntry { OperationType = OutboxOperationType.DeleteStoredReagent, PayloadJson = json, RelatedClientId = Guid.Empty };

        Assert.Equal(
            "Cupcake can't read this saved change.",
            Assert.Throws<SyncException>(() => OutboxPayload.Read<DeleteStoredReagentPayload>(entry)).Message);
    }

    [Fact]
    public async Task EveryOperationHasALabelAndATitle()
    {
        using var harness = new SyncHarness();
        using var context = harness.Notebook.CreateContext();
        var section = new CachedProtocolSection { Order = 0, SectionDescription = "Setup" };
        var note = new CachedStepAnnotation
        {
            SessionClientId = Guid.NewGuid(),
            StepClientId = Guid.NewGuid(),
            AnnotationText = "",
            Transcription = "WEBVTT\n\n00:00.000 --> 00:02.000\nSpin it down\n",
        };
        context.AddRange(section, note);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        foreach (var operation in Enum.GetValues<OutboxOperationType>())
        {
            Assert.NotEmpty(operation.Label());
            Assert.NotEmpty(await TitleAsync(operation, Guid.NewGuid()));
        }

        Assert.Equal("Create section: Setup", await TitleAsync(OutboxOperationType.CreateSection, section.ClientId));
        Assert.Equal("Create section: Untitled Section", await TitleAsync(OutboxOperationType.CreateSection, Guid.NewGuid()));
        Assert.Equal("Add audio note: Spin it down", await TitleAsync(OutboxOperationType.CreateStepAudioAnnotation, note.ClientId));

        Task<string> TitleAsync(OutboxOperationType operation, Guid related) => context.TitleAsync(
            new OutboxEntry { OperationType = operation, PayloadJson = OutboxPayload.Empty, RelatedClientId = related },
            TestContext.Current.CancellationToken);
    }
}

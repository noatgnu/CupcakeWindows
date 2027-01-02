using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Tests.Browsing;
using Cupcake.Core.Tests.Sync;
using Xunit;

namespace Cupcake.Core.Tests.Editing;

public sealed class ProtocolsIoTests : IDisposable
{
    private const string Account = "GET protocols-io/account/";
    private const string Connected = """{"connected": true, "username": "me", "name": "", "connected_at": null, "last_used_at": null}""";
    private readonly SyncHarness harness = new();
    private readonly CachedProtocol protocol = new() { ServerId = 4, ProtocolTitle = "Lysis", Enabled = true };
    private readonly CachedSession session = new() { ServerId = 6, Name = "Run", Enabled = true, Status = "in_progress" };

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private RecordEditor Editor => new(new BrowseSource(harness.Notebook, harness.Sync, () => false, new FixedClock(DateTimeOffset.UnixEpoch)));

    public void Dispose() => harness.Dispose();

    [Fact]
    public async Task TheFormSaysWhatIsReplacedAndNeedsAUsableFactor()
    {
        await harness.SaveAsync(protocol);
        harness.On(Account, Connected).On(
            "GET protocols-io/protocols/4/exports/",
            $"[{Export("https://p.io/view/a", "null")}, {Export("https://p.io/view/copy", "6")}]");
        var form = await Editor.OpenAsync(new RecordEdit.ExportProtocolToProtocolsIo(protocol.ClientId), Cancellation);
        Assert.Contains("are deleted", form.Message, StringComparison.Ordinal);
        Assert.Equal(["https://p.io/view/a"], Assert.IsType<TextField>(form.Fields[0]).Suggestions);
        var values = form.CreateValues();
        Assert.Equal(["", "Copy made for a session"], form.Preview!(values).Lines.Select(line => line.Note));
        Assert.Equal("Address, URI or GUID is needed.", form.ProblemWith(values));
        values["target"] = "a";
        values["scale"] = 0.0;
        Assert.Equal("Enter a scaling factor above zero.", form.ProblemWith(values));
        values["scale"] = 1.5;
        Assert.Null(form.ProblemWith(values));
    }

    [Theory]
    [InlineData("null", "null", 0, false, "Export the protocol to protocols.io first", 0)]
    [InlineData("null", "null", 2, false, "No run yet, 2 varied steps. A protocols.io copy with the variations is made.", 0)]
    [InlineData("export", "null", 0, false, "Protocol exported, no run yet", 1)]
    [InlineData("export", "run", 1, true, "Already exported, 1 varied step", 1)]
    [InlineData("null", "run", 0, false, "Already exported, but the step variations changed since", 1)]
    public async Task EachProtocolOfASessionShowsWhereItStands(
        string export, string run, int varied, bool isCurrent, string expected, int selected)
    {
        await harness.SaveAsync(session);
        harness.On(Account, Connected).On(
            "GET protocols-io/sessions/6/status/",
            $$"""
            [{"protocol": 4, "protocol_title": "Lysis", "protocol_export": {{(export == "null" ? export : Export("https://p.io/view/a", "null"))}},
              "varied_steps": {{varied}}, "run": {{(run == "null" ? run : Run)}}, "run_is_current": {{(isCurrent ? "true" : "false")}}}]
            """);
        var form = await Editor.OpenAsync(new RecordEdit.ExportSessionToProtocolsIo(session.ClientId), Cancellation);
        var list = Assert.IsType<ChecklistField>(form.Fields[0]);
        Assert.Equal(expected, Assert.Single(list.Options).Detail);
        Assert.Equal(selected, list.Selected.Count);
    }

    [Fact]
    public async Task WarningsAreShownAndOnlyWebPagesOpen()
    {
        harness.On(
            "GET async-tasks/t1/",
            """
            {"id": "t1", "status": "SUCCESS", "result": {"success": true, "protocol_url": "file:///c:/x", "steps_saved": 3,
             "steps_deleted": ["A"], "warnings": ["2 step(s) outside any section were not exported"]}}
            """);
        var form = await Editor.OpenAsync(new RecordEdit.OpenProtocolsIoResult("t1"), Cancellation);
        Assert.Equal("3 steps saved. 1 other step deleted.\n2 step(s) outside any section were not exported", form.Message);
        await Assert.ThrowsAsync<Cupcake.Core.Sync.SyncException>(() => form.SubmitAsync(form.CreateValues(), Cancellation));
    }

    private static string Export(string url, string session) =>
        $$"""
        {"id": 1, "protocol": 4, "session": {{session}}, "variation_hash": "", "exported_by": 1, "exported_by_username": "me", "protocols_io_id": 9,
         "protocols_io_guid": "G", "protocols_io_uri": "a", "protocols_io_url": "{{url}}", "step_ids": [1], "exported_at": "1970-01-01T00:00:00Z"}
        """;

    private const string Run =
        """
        {"id": 2, "session": 6, "protocol": 4, "protocol_title": "Lysis", "protocol_export": 1, "exported_by": 1, "exported_by_username": "me",
         "record_id": 3, "record_guid": "R", "record_url": "https://p.io/run/R", "item_id": 5, "title": "Run", "comment_count": 0,
         "created_at": "1970-01-01T00:00:00Z", "exported_at": "1970-01-01T00:00:00Z"}
        """;
}

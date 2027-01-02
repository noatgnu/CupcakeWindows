using Cupcake.Core.Browsing;
using Cupcake.Core.Editing;
using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Cupcake.Core.Tests.Backend;

public sealed partial class EditScenario
{
    private const string OnProtocolsIo = "Export to protocols.io";

    public static Task RunProtocolsIoAsync(BackendContext backend) => RunAsync(backend, scenario => scenario.ProtocolsIoAsync());

    private async Task ProtocolsIoAsync()
    {
        var made = await backend.PostAsync<CreateProtocolRequest, ProtocolDto>(
            "protocols/", new CreateProtocolRequest { ProtocolTitle = "Lysis", Enabled = true });
        var section = await backend.PostAsync<CreateProtocolSectionRequest, SavedProtocolSectionDto>(
            "sections/", new CreateProtocolSectionRequest { Protocol = made.Id, SectionDescription = "Prepare", Order = 0 });
        var step = await backend.PostAsync<CreateProtocolStepRequest, ProtocolStepDto>(
            "steps/",
            new CreateProtocolStepRequest { Protocol = made.Id, StepSection = section.Id, StepDescription = "Chill the buffer", StepDuration = 60, Order = 0 });
        var run = await backend.PostAsync<CreateSessionRequest, SessionDto>(
            "sessions/", new CreateSessionRequest { Name = "Lysis run", Enabled = true, Protocols = [made.Id] });
        await backend.PostAsync<CreateStepAnnotationRequest, StepAnnotationDto>(
            "step-annotations/",
            new CreateStepAnnotationRequest { Session = run.Id, Step = step.Id, AnnotationData = new AnnotationDataRequest { Annotation = "Clear" } });
        await sync.SyncAllAsync();
        await SignedInAsync(null);
        var protocol = new RecordLink.Protocol(await ProtocolIdAsync(made.Id));
        var session = new RecordLink.Session(await SessionIdAsync(run.Id));

        var connect = await OpenFormAsync(protocol);
        Assert.Equal("Connect protocols.io", connect.Title);
        var refused = await Assert.ThrowsAsync<ApiHttpException>(() => SubmitAsync(connect, ("token", "wrong-token")));
        Assert.StartsWith("protocols.io did not accept this token", refused.UserFacingMessage, StringComparison.Ordinal);
        var export = (await SubmitAsync(connect, ("token", "good-token"))).Next!;
        Assert.Equal(OnProtocolsIo, export.Title);
        Assert.Null(export.Preview);
        await SubmitAsync(export, ("target", "nowhere"));
        var task = await FinishedAsync();
        Assert.Contains("Protocol not found", task.Text, StringComparison.Ordinal);
        Assert.Contains(task.Edits, option => option.Label == "Retry");
        var page = $"https://www.protocols.io/view/target-{run.Id}";
        await SubmitAsync(await OpenFormAsync(protocol), ("target", page), ("scale", 2.0));
        var result = await FormAsync((await FinishedAsync()).Edits.Single(option => option.Label == "View Result").Edit);
        Assert.Equal("1 step saved.", result.Message);
        Assert.Equal(page, Assert.Single(Assert.IsType<ChoiceField>(result.Fields[0]).Options).Id);
        Assert.Equal(new Uri(page), (await SubmitAsync(result)).OpensPage);
        export = await OpenFormAsync(protocol);
        Assert.Equal([page], Assert.IsType<TextField>(export.Fields[0]).Suggestions);
        Assert.Equal(page, Assert.Single(export.Preview!(export.CreateValues()).Lines).Title);

        Assert.Equal("Protocol exported, no run yet", await StatusAsync());
        await SubmitAsync(await OpenFormAsync(session));
        result = await FormAsync((await FinishedAsync()).Edits.Single(option => option.Label == "View Result").Edit);
        var written = Assert.Single(Assert.IsType<ChoiceField>(result.Fields[0]).Options);
        Assert.Equal(("Lysis run", "1 comment added"), (written.Label, written.Detail));
        Assert.StartsWith("https://www.protocols.io/run/", written.Id, StringComparison.Ordinal);
        Assert.Equal("Already exported", await StatusAsync());
        await ChooseAsync(
            (await OpenAsync(session)).Sections[0].Items.OfType<StepItem>().First(), "Add Variation", ("description", "On ice"), ("duration", 30));
        Assert.Equal("Already exported, but the step variations changed since, 1 varied step", await StatusAsync());

        var account = await RefreshAsync(new RecordLink.ProtocolsIoAccount());
        Assert.Equal(["Stand In", "stand-in"], account.Sections[0].Items.Cast<FieldItem>().Take(2).Select(field => field.Value));
        await ChooseAsync(account, "Disconnect");
        account = await RefreshAsync(new RecordLink.ProtocolsIoAccount());
        Assert.Empty(account.Sections[0].Items);
        Assert.Equal("Connect", Assert.Single(account.Edits).Label);

        async Task<EditForm> OpenFormAsync(RecordLink link) =>
            await FormAsync((await OpenAsync(link)).Edits.Single(option => option.Label == OnProtocolsIo).Edit);

        async Task<string> StatusAsync() => Assert.Single(Assert.IsType<ChecklistField>((await OpenFormAsync(session)).Fields[0]).Options).Detail;

        async Task<EntryItem> FinishedAsync()
        {
            while (true)
            {
                var newest = Assert.IsType<EntryItem>((await RefreshAsync(new RecordLink.ServerTasks())).Sections[0].Items[0]);
                if (newest.Edits[^1].Label == "Delete")
                {
                    return newest;
                }

                await Task.Delay(500, backend.CancellationToken);
            }
        }
    }

    private async Task<EditResult> SubmitAsync(EditForm form, params (string Key, object? Value)[] entries)
    {
        var values = form.CreateValues();
        foreach (var (key, value) in entries)
        {
            values[key] = value;
        }

        return await form.SubmitAsync(values, backend.CancellationToken);
    }

    private async Task<Guid> SessionIdAsync(long serverId)
    {
        using var context = notebook.CreateContext();
        return (await context.Set<CachedSession>().SingleAsync(row => row.ServerId == serverId, backend.CancellationToken)).ClientId;
    }
}

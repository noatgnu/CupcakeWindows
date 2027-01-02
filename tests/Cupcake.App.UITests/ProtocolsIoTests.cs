using Cupcake.Core.Navigation;
using Cupcake.Core.Networking.Dtos;
using FlaUI.Core.Tools;
using Xunit;

namespace Cupcake.App.UITests;

[Collection("Cupcake app")]
public sealed class ProtocolsIoTests
{
    private const string StandInVariable = "CUPCAKE_TEST_PROTOCOLS_IO_STANDIN";
    private const string Export = "Export to protocols.io";

    [Fact]
    public async Task AProtocolAndItsSessionAreExported()
    {
        Assert.SkipWhen(
            string.IsNullOrEmpty(Environment.GetEnvironmentVariable(StandInVariable)),
            $"{StandInVariable} is not set, so the backend could reach the real protocols.io.");
        var address = new Uri(SyncTests.LocalServer());
        var name = $"Lysis {Guid.NewGuid():N}"[..14];
        using (var client = await TestServer.SignInAsync(address))
        {
            await client.DeleteAsync("protocols-io/account/disconnect/");
            var protocol = await client.PostAsync<CreateProtocolRequest, ProtocolDto>(
                "protocols/", new CreateProtocolRequest { ProtocolTitle = name, Enabled = true });
            var section = await client.PostAsync<CreateProtocolSectionRequest, SavedProtocolSectionDto>(
                "sections/", new CreateProtocolSectionRequest { Protocol = protocol.Id, SectionDescription = "Prepare", Order = 0 });
            await client.PostAsync<CreateProtocolStepRequest, ProtocolStepDto>(
                "steps/",
                new CreateProtocolStepRequest { Protocol = protocol.Id, StepSection = section.Id, StepDescription = "Chill", StepDuration = 60, Order = 0 });
            await client.PostAsync<CreateSessionRequest, SessionDto>(
                "sessions/", new CreateSessionRequest { Name = name, Enabled = true, Protocols = [protocol.Id] });
        }

        using var app = new CupcakeAppDriver();
        app.SignIn(address.AbsoluteUri, "recorder");
        app.Open(AppSection.Settings);
        Retry.WhileFalse(
            () => app.WaitFor("LastSynced").Name.StartsWith("Last synced at", StringComparison.Ordinal), TimeSpan.FromSeconds(30), throwOnTimeout: true);
        app.Press("ProtocolsIoAccountButton");
        app.SwitchTo("protocols.io");
        app.PressEdit("Connect");
        app.Enter("tokenField", "good-token");
        app.Submit();
        app.WaitForText("Stand In");
        Capture(app, "protocols-io-account", "Your protocols.io account is connected with an access token.");

        app.SwitchTo("Cupcake");
        app.Open(AppSection.Protocols);
        app.OpenRow(name);
        app.ChooseEdit(Export);
        app.EnterText("targetField", $"target-{name.Replace(' ', '-')}");
        Capture(app, "protocols-io-export", "A protocol is written into a protocols.io protocol you choose.");
        app.Submit();
        app.WaitForText("Check Async Tasks in Jobs for progress and the result.");
        app.Press("CloseButton");
        app.Open(AppSection.Jobs);
        app.ChooseListEdit("Async Tasks");
        app.PressFirstEdit("View Result");
        app.WaitForText("1 step saved.");
        app.Press("CloseButton");

        app.Open(AppSection.Sessions);
        app.OpenRow(name);
        app.ChooseEdit(Export);
        app.WaitForText("Protocol exported, no run yet");
        Capture(app, "protocols-io-session-export", "A session is exported as a protocols.io run for each protocol.");
        app.Submit();
        app.WaitForText("Check Async Tasks in Jobs for progress and the result.");
        app.Press("CloseButton");

        app.SwitchTo("protocols.io");
        app.PressEdit("Disconnect");
        app.Submit();
        app.WaitForNoText("Stand In");
    }

    private static void Capture(CupcakeAppDriver app, string name, string caption)
    {
        if (Environment.GetEnvironmentVariable(ManualScreenshots.DirectoryVariable) is { Length: > 0 } directory)
        {
            new ManualScreenshots(directory).Save(app.Window, "gui-windows", name, caption);
        }
    }
}

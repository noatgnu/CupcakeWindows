using Cupcake.Core.Auth;
using Cupcake.Core.Navigation;
using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using FlaUI.Core.Tools;
using Xunit;

namespace Cupcake.App.UITests;

[Collection("Cupcake app")]
public sealed class LiveUpdateTests
{
    [Fact]
    public async Task ATimerStartedElsewhereShowsWithoutClosingAnOpenMenu()
    {
        var server = SyncTests.LocalServer();
        using var http = new HttpClient();
        var client = new ApiClient(http, new Uri(server));
        var auth = new AuthService(client);
        var login = await auth.LoginAsync("recorder", "cupcake-test-password", Cancellation);
        var authorization = AuthService.DeviceAuthorization((await auth.CreateDeviceTokenAsync(login, "Cupcake Windows (UI TESTS)", Cancellation)).Token);
        var name = $"Live {Guid.NewGuid():N}"[..13];
        var protocol = await PostAsync<ProtocolDto>("protocols/", new { protocol_title = name, enabled = true });
        var section = await PostAsync<SavedProtocolSectionDto>("sections/", new { protocol = protocol.Id, section_description = "Fix", order = 0 });
        var step = await PostAsync<ProtocolStepDto>(
            "steps/", new { protocol = protocol.Id, step_section = section.Id, step_description = "Wait", step_duration = 600, order = 0 });
        var session = await PostAsync<SessionDto>("sessions/", new { name, protocols = new[] { protocol.Id } });
        var timer = await PostAsync<TimeKeeperDto>(
            "time-keepers/", new { session = session.Id, step = step.Id, current_duration = 600, original_duration = 600 });

        using var app = new CupcakeAppDriver();
        app.SignIn(server, "recorder");
        app.Open(AppSection.Settings);
        Retry.WhileFalse(
            () => app.WaitFor("LastSynced").Name.StartsWith("Last synced at", StringComparison.Ordinal), TimeSpan.FromSeconds(30), throwOnTimeout: true);
        app.Open(AppSection.Sessions);
        app.OpenRow(name);
        app.WaitForText("Start Timer, step 1");
        await Task.Delay(TimeSpan.FromSeconds(2), Cancellation);
        app.PressNamed("MoreEditsButton", "More actions, step 1");
        app.WaitForText("Add Photo");
        await PostAsync<TimeKeeperActionResponse>($"time-keepers/{timer.Id}/start_timer/", new { });
        app.WaitForText("Stop Timer, step 1");
        app.PressNamed("EditMenuItem", "Add Photo");
        app.Dismiss();
        await PostAsync<TimeKeeperActionResponse>($"time-keepers/{timer.Id}/stop_timer/", new { });
        app.WaitForText("Start Timer, step 1");

        Task<T> PostAsync<T>(string path, object body) =>
            client.SendAsync<object, T>(HttpMethod.Post, path, body, null, authorization, Cancellation);
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;
}

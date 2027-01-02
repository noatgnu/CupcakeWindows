using System.Text.Json;
using Xunit;

namespace Cupcake.Core.Tests.Backend;

[Collection("Backend")]
public sealed class BackendTests
{
    private const string ServerVariable = "CUPCAKE_TEST_SERVER";
    private const string StandInVariable = "CUPCAKE_TEST_PROTOCOLS_IO_STANDIN";
    private const string RecordVariable = "CUPCAKE_RECORD_DIR";

    public static TheoryData<string> ScenarioNames => [.. BackendScenarios.All.Keys];

    [Theory]
    [MemberData(nameof(ScenarioNames))]
    public async Task ReplaysRecordedResponses(string scenario)
    {
        var file = Path.Combine(AppContext.BaseDirectory, "Fixtures", $"{scenario}.json");
        var recording = JsonSerializer.Deserialize<Recording>(await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken))!;
        var handler = new ReplayHandler(recording);
        using var httpClient = new HttpClient(handler);

        await RunAsync(scenario, httpClient, new Uri(recording.BaseUrl));

        handler.AssertFinished();
    }

    [Theory]
    [MemberData(nameof(ScenarioNames))]
    public async Task RunsAgainstLiveBackend(string scenario)
    {
        var server = Environment.GetEnvironmentVariable(ServerVariable);
        Assert.SkipWhen(string.IsNullOrEmpty(server), $"{ServerVariable} is not set.");
        var baseUrl = new Uri(server!);
        Assert.True(baseUrl.IsLoopback, "These tests write data, so they only run against a backend on this computer.");
        Assert.SkipWhen(
            scenario == BackendScenarios.ProtocolsIo && string.IsNullOrEmpty(Environment.GetEnvironmentVariable(StandInVariable)),
            $"{StandInVariable} is not set, so the backend could reach the real protocols.io.");
        var handler = new RecordingHandler(baseUrl);
        using var httpClient = new HttpClient(handler);

        await RunAsync(scenario, httpClient, baseUrl);

        if (Environment.GetEnvironmentVariable(RecordVariable) is { Length: > 0 } directory)
        {
            handler.Write(Path.Combine(directory, $"{scenario}.json"));
        }
    }

    private static Task RunAsync(string scenario, HttpClient httpClient, Uri baseUrl) =>
        BackendScenarios.All[scenario](new BackendContext(httpClient, baseUrl, TestContext.Current.CancellationToken));
}

using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Cupcake.Core.Tests.Backend;

public sealed class RecordingHandler(Uri baseUrl) : DelegatingHandler(new SocketsHttpHandler())
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static readonly HashSet<string> SecretFields = ["access_token", "refresh_token", "access", "refresh", "token"];
    private readonly List<Exchange> exchanges = [];
    private readonly Dictionary<string, string> secrets = [];

    public void Write(string file)
    {
        var recording = JsonSerializer.Serialize(new Recording(baseUrl.AbsoluteUri, exchanges), Options);
        foreach (var (secret, replacement) in secrets)
        {
            recording = recording.Replace(secret, replacement, StringComparison.Ordinal);
        }

        File.WriteAllText(file, recording.ReplaceLineEndings("\n") + "\n");
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var requestBody = await RequestText.ReadAsync(request, cancellationToken);
        var response = await base.SendAsync(request, cancellationToken);
        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        var body = Encoding.UTF8.GetString(bytes);
        CollectSecrets(body);
        exchanges.Add(new Exchange(request.Method.Method, request.RequestUri!.PathAndQuery, requestBody, (int)response.StatusCode, body));
        return response;
    }

    private void CollectSecrets(string body)
    {
        try
        {
            Collect(JsonNode.Parse(body));
        }
        catch (JsonException)
        {
        }
    }

    private void Collect(JsonNode? node)
    {
        if (node is JsonArray array)
        {
            foreach (var item in array)
            {
                Collect(item);
            }
        }
        else if (node is JsonObject values)
        {
            foreach (var (name, value) in values)
            {
                if (SecretFields.Contains(name) && value?.GetValueKind() == JsonValueKind.String)
                {
                    secrets.TryAdd(value.GetValue<string>(), $"recorded-{name}-{secrets.Count + 1}");
                }

                Collect(value);
            }
        }
    }
}

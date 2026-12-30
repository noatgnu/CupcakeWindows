using System.Net;
using System.Text.Json;

namespace Cupcake.Core.Networking;

public abstract class ApiException(string message, Exception? innerException) : Exception(message, innerException)
{
    public virtual string UserFacingMessage => Message;
}

public sealed class ApiTransportException(Exception? innerException, string message = "The server could not be reached.")
    : ApiException(message, innerException);

public sealed class ApiDecodingException(byte[] body, Exception? innerException)
    : ApiException("The server sent a response Cupcake could not read.", innerException)
{
    public byte[] Body { get; } = body;
}

public sealed class ApiHttpException(HttpStatusCode statusCode, byte[] body)
    : ApiException($"The server returned an error ({(int)statusCode}).", null)
{
    public HttpStatusCode StatusCode { get; } = statusCode;

    public byte[] Body { get; } = body;

    public override string UserFacingMessage
    {
        get
        {
            var messages = new List<string>();
            foreach (var (name, value) in Fields())
            {
                if (value.ValueKind == JsonValueKind.String)
                {
                    messages.Add(name is "detail" or "error" ? value.GetString()! : $"{name}: {value.GetString()}");
                }
                else if (value.ValueKind == JsonValueKind.Array && value.EnumerateArray().All(item => item.ValueKind == JsonValueKind.String))
                {
                    messages.AddRange(value.EnumerateArray().Select(item =>
                        name is "non_field_errors" or "detail" or "error" ? item.GetString()! : $"{name}: {item.GetString()}"));
                }
            }

            return messages.Count == 0 ? Message : string.Join('\n', messages);
        }
    }

    public bool IsIdempotentRequestInProgress =>
        StatusCode == HttpStatusCode.Conflict
        && Fields().Any(entry =>
            entry.Name == "detail"
            && entry.Value.ValueKind == JsonValueKind.String
            && entry.Value.GetString()!.Contains(IdempotencyKey.HeaderName, StringComparison.Ordinal)
            && entry.Value.GetString()!.Contains("still being processed", StringComparison.Ordinal));

    private List<(string Name, JsonElement Value)> Fields()
    {
        try
        {
            using var document = JsonDocument.Parse(Body);
            return document.RootElement.ValueKind == JsonValueKind.Object
                ? [.. document.RootElement.EnumerateObject().Select(property => (property.Name, property.Value.Clone()))]
                : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}

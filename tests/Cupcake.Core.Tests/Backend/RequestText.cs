using System.Net.Http.Headers;

namespace Cupcake.Core.Tests.Backend;

public static class RequestText
{
    private const string Boundary = "recorded-boundary";

    public static async Task<string?> ReadAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.Content is null)
        {
            return null;
        }

        var text = await request.Content.ReadAsStringAsync(cancellationToken);
        var boundary = request.Content.Headers.ContentType?.Parameters
            .FirstOrDefault(parameter => parameter.Name == "boundary") is NameValueHeaderValue { Value: { } value }
            ? value.Trim('"')
            : null;
        return boundary is null ? text : text.Replace(boundary, Boundary, StringComparison.Ordinal);
    }
}

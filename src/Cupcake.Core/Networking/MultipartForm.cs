using System.Net.Http.Headers;
using System.Text;

namespace Cupcake.Core.Networking;

public sealed class MultipartForm
{
    private readonly List<Func<HttpContent>> parts = [];

    public MultipartForm AddField(string name, string value)
    {
        parts.Add(() => WithDisposition(new ByteArrayContent(Encoding.UTF8.GetBytes(value)), $"form-data; name={Quote(name)}"));
        return this;
    }

    public MultipartForm AddFile(string name, string fileName, string mediaType, ReadOnlyMemory<byte> data)
    {
        parts.Add(() =>
        {
            var content = WithDisposition(new ReadOnlyMemoryContent(data), $"form-data; name={Quote(name)}; filename={Quote(fileName)}");
            content.Headers.ContentType = MediaTypeHeaderValue.Parse(mediaType);
            return content;
        });
        return this;
    }

    internal HttpContent ToContent()
    {
        var content = new MultipartContent("form-data") { HeaderEncodingSelector = (_, _) => Encoding.UTF8 };
        foreach (var part in parts)
        {
            content.Add(part());
        }

        return content;
    }

    private static HttpContent WithDisposition(HttpContent content, string disposition)
    {
        content.Headers.TryAddWithoutValidation("Content-Disposition", disposition);
        return content;
    }

    private static string Quote(string value)
    {
        var escaped = value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal)
            .ReplaceLineEndings(" ");
        return $"\"{escaped}\"";
    }
}

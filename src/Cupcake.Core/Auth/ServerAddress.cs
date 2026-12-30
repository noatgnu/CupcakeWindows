namespace Cupcake.Core.Auth;

public static class ServerAddress
{
    public const string Default = "https://cupcake.proteo.info/api/v1/";

    private const string ApiPath = "/api/v1/";

    public static Uri? Parse(string? input)
    {
        var text = input?.Trim() ?? "";
        if (text.Length == 0)
        {
            return null;
        }

        if (!text.Contains("://", StringComparison.Ordinal))
        {
            text = $"https://{text}";
        }

        if (!Uri.TryCreate(text, UriKind.Absolute, out var url)
            || (url.Scheme != Uri.UriSchemeHttps && url.Scheme != Uri.UriSchemeHttp)
            || url.Host.Length == 0
            || url.UserInfo.Length > 0
            || url.Query.Length > 0
            || url.Fragment.Length > 0)
        {
            return null;
        }

        var path = url.AbsolutePath == "/" ? ApiPath : $"{url.AbsolutePath.TrimEnd('/')}/";
        return new UriBuilder(url) { Path = path }.Uri;
    }

    public static bool SendsPasswordUnencrypted(Uri url) => url.Scheme == Uri.UriSchemeHttp && !url.IsLoopback;
}

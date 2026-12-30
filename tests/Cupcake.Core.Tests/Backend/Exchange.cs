namespace Cupcake.Core.Tests.Backend;

public sealed record Exchange(string Method, string PathAndQuery, string? RequestBody, int Status, string ResponseBody);

public sealed record Recording(string BaseUrl, IReadOnlyList<Exchange> Exchanges);

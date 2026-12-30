using Cupcake.Core.Auth;
using Xunit;

namespace Cupcake.Core.Tests.Auth;

public sealed class ServerAddressTests
{
    [Theory]
    [InlineData("cupcake.proteo.info", "https://cupcake.proteo.info/api/v1/")]
    [InlineData(" https://Cupcake.proteo.info/api/v1 ", "https://cupcake.proteo.info/api/v1/")]
    [InlineData("http://localhost:8000", "http://localhost:8000/api/v1/")]
    [InlineData("https://lab.example.org/cupcake/api/v1/", "https://lab.example.org/cupcake/api/v1/")]
    public void CompletesTheAddress(string input, string expected)
    {
        Assert.Equal(expected, ServerAddress.Parse(input)?.AbsoluteUri);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("ftp://example.org")]
    [InlineData("https://user:secret@example.org")]
    [InlineData("https://example.org/?a=1")]
    [InlineData("not a server")]
    public void RejectsUnusableAddresses(string? input)
    {
        Assert.Null(ServerAddress.Parse(input));
    }

    [Theory]
    [InlineData("http://lab.example.org", true)]
    [InlineData("http://127.0.0.1:8000", false)]
    [InlineData("https://lab.example.org", false)]
    public void FlagsUnencryptedPasswords(string input, bool expected)
    {
        Assert.Equal(expected, ServerAddress.SendsPasswordUnencrypted(ServerAddress.Parse(input)!));
    }
}

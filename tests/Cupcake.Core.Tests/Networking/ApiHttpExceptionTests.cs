using System.Net;
using System.Text;
using Cupcake.Core.Networking;
using Xunit;

namespace Cupcake.Core.Tests.Networking;

public sealed class ApiHttpExceptionTests
{
    [Theory]
    [InlineData("""{"lab_group": ["Lab group is required"]}""", "lab_group: Lab group is required")]
    [InlineData("""{"non_field_errors": ["Overlapping booking"]}""", "Overlapping booking")]
    [InlineData("""{"detail": "Not allowed"}""", "Not allowed")]
    [InlineData("""{"error": "Invalid credentials"}""", "Invalid credentials")]
    [InlineData("not json", "The server returned an error (400).")]
    [InlineData("[1]", "The server returned an error (400).")]
    public void ExplainsTheServersAnswer(string body, string expected)
    {
        Assert.Equal(expected, new ApiHttpException(HttpStatusCode.BadRequest, Encoding.UTF8.GetBytes(body)).UserFacingMessage);
    }

    [Fact]
    public void RecognisesARequestStillInProgress()
    {
        var body = Encoding.UTF8.GetBytes("""{"detail": "A request with this Idempotency-Key is still being processed."}""");

        Assert.True(new ApiHttpException(HttpStatusCode.Conflict, body).IsIdempotentRequestInProgress);
        Assert.False(new ApiHttpException(HttpStatusCode.BadRequest, body).IsIdempotentRequestInProgress);
        Assert.False(new ApiHttpException(HttpStatusCode.Conflict, "{}"u8.ToArray()).IsIdempotentRequestInProgress);
    }
}

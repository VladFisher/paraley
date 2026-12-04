using System.Net;
using Parley.Translate;

namespace Parley.Tests;

public class OpenRouterTests
{
    [Fact]
    public void BodyTurnsReasoningOffUnlessPlain()
    {
        var body = OpenRouterClient.Body("google/gemini-2.5-flash-lite", "sys", "user", plain: false);
        Assert.Equal("none", body["reasoning"]?["effort"]?.GetValue<string>());
        Assert.Equal("system", body["messages"]?[0]?["role"]?.GetValue<string>());
        Assert.Null(OpenRouterClient.Body("m", "s", "u", plain: true)["reasoning"]);
    }

    [Theory]
    [InlineData(401, "", "Ключ OpenRouter не подходит")]
    [InlineData(402, "", "На счёте OpenRouter закончились деньги")]
    [InlineData(500, """{"error":{"message":"Provider down"}}""", "OpenRouter: Provider down")]
    [InlineData(503, "not json", "OpenRouter: HTTP 503")]
    public void FailureMessages(int status, string body, string expected) =>
        Assert.Equal(expected, OpenRouterClient.Failure((HttpStatusCode)status, body).Message);
}

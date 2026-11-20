using ForgeGate.Api.Diagnostics;
using Microsoft.AspNetCore.Http;

namespace ForgeGate.IntegrationTests.Diagnostics;

public class RequestMetadataDiagnosticsMiddlewareTests
{
    [Fact]
    public void Headers_CredentialsRedacted_OthersKept()
    {
        var headers = new HeaderDictionary
        {
            ["Authorization"] = "Bearer sk-secret",
            ["X-Api-Key"] = "sk-secret2",
            ["Cookie"] = "a=b",
            ["User-Agent"] = "vscode/1.0",
            ["X-Request-Id"] = "abc"
        };

        var text = RequestMetadataDiagnosticsMiddleware.DescribeHeaders(headers);

        Assert.DoesNotContain("sk-secret", text);
        Assert.DoesNotContain("a=b", text);
        Assert.Contains("Authorization=<redacted>", text);
        Assert.Contains("User-Agent=vscode/1.0", text);
        Assert.Contains("X-Request-Id=abc", text);
    }

    [Fact]
    public void Body_MessageContentsNeverLogged_OnlyCounts()
    {
        var body = """
        {"model":"gpt-4","stream":true,"user":"u-123",
         "messages":[{"role":"user","content":"my secret prompt"}],
         "tools":[{"type":"function"}],
         "metadata":{"conversation_id":"c-42"}}
        """;

        var text = RequestMetadataDiagnosticsMiddleware.DescribeBody(body);

        Assert.DoesNotContain("my secret prompt", text);
        Assert.Contains("messages=array[1]", text);
        Assert.Contains("tools=array[1]", text);
        Assert.Contains("model=\"gpt-4\"", text);
        Assert.Contains("stream=true", text);
        Assert.Contains("user=\"u-123\"", text);
        Assert.Contains("conversation_id:\"c-42\"", text);
    }

    [Fact]
    public void Body_LongStrings_ReducedToLength()
    {
        var body = $"{{\"note\":\"{new string('x', 200)}\"}}";

        var text = RequestMetadataDiagnosticsMiddleware.DescribeBody(body);

        Assert.Contains("<string len=200>", text);
        Assert.DoesNotContain("xxxxxxxx", text);
    }

    [Theory]
    [InlineData(null, "<skipped: body too large>")]
    [InlineData("", "<empty>")]
    [InlineData("not json", "<invalid json>")]
    [InlineData("[1,2]", "<json Array>")]
    public void Body_EdgeCases(string? input, string expected)
    {
        Assert.Equal(expected, RequestMetadataDiagnosticsMiddleware.DescribeBody(input));
    }
}

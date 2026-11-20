using System.Text;
using System.Text.Json;

namespace ForgeGate.Api.Diagnostics;

/// <summary>
/// Opt-in diagnostics for the Session Resolver investigation (Slice 34):
/// logs what a real client (e.g. VS Code Custom Endpoint) actually sends, to find
/// stable conversation identifiers. Enabled via <c>Diagnostics:LogRequestMetadata=true</c>.
///
/// Safety: credential headers are redacted; message and tool contents are never logged
/// (only counts / shapes); long string values are reduced to their length.
/// </summary>
public sealed class RequestMetadataDiagnosticsMiddleware
{
    private const int MaxBodyBytes = 2 * 1024 * 1024;
    private const int MaxScalarLength = 64;

    private static readonly HashSet<string> RedactedHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Authorization", "Proxy-Authorization", "Cookie", "Set-Cookie",
        "X-Api-Key", "Api-Key", "X-Auth-Token", "X-Forgegate-Api-Key"
    };

    private static readonly HashSet<string> ContentKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "messages", "tools", "functions", "input", "prompt"
    };

    private readonly RequestDelegate _next;
    private readonly ILogger<RequestMetadataDiagnosticsMiddleware> _logger;

    public RequestMetadataDiagnosticsMiddleware(
        RequestDelegate next,
        ILogger<RequestMetadataDiagnosticsMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (HttpMethods.IsPost(context.Request.Method)
            && context.Request.Path.StartsWithSegments("/v1"))
        {
            context.Request.EnableBuffering();
            var body = await ReadBodyAsync(context.Request);
            context.Request.Body.Position = 0;

            _logger.LogInformation(
                "Request metadata {Method} {Path} headers={Headers} body={Body}",
                context.Request.Method,
                context.Request.Path.Value,
                DescribeHeaders(context.Request.Headers),
                DescribeBody(body));
        }

        await _next(context);
    }

    private static async Task<string?> ReadBodyAsync(HttpRequest request)
    {
        if (request.ContentLength is > MaxBodyBytes)
            return null;

        using var reader = new StreamReader(request.Body, Encoding.UTF8, leaveOpen: true);
        return await reader.ReadToEndAsync();
    }

    public static string DescribeHeaders(IHeaderDictionary headers)
    {
        var parts = headers
            .OrderBy(h => h.Key, StringComparer.OrdinalIgnoreCase)
            .Select(h => RedactedHeaders.Contains(h.Key)
                ? $"{h.Key}=<redacted>"
                : $"{h.Key}={h.Value}");
        return string.Join("; ", parts);
    }

    public static string DescribeBody(string? body)
    {
        if (body == null)
            return "<skipped: body too large>";
        if (string.IsNullOrWhiteSpace(body))
            return "<empty>";

        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return $"<json {doc.RootElement.ValueKind}>";

            var parts = doc.RootElement.EnumerateObject()
                .Select(p => $"{p.Name}={DescribeValue(p.Name, p.Value)}");
            return string.Join("; ", parts);
        }
        catch (JsonException)
        {
            return "<invalid json>";
        }
    }

    private static string DescribeValue(string name, JsonElement value)
    {
        if (ContentKeys.Contains(name))
        {
            return value.ValueKind == JsonValueKind.Array
                ? $"array[{value.GetArrayLength()}]"
                : $"<{value.ValueKind}>";
        }

        return value.ValueKind switch
        {
            JsonValueKind.String => DescribeString(value.GetString()),
            JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False or JsonValueKind.Null
                => value.GetRawText(),
            JsonValueKind.Array => $"array[{value.GetArrayLength()}]",
            JsonValueKind.Object => "{" + string.Join(", ", value.EnumerateObject()
                .Select(p => $"{p.Name}:{DescribeValue(p.Name, p.Value)}")) + "}",
            _ => $"<{value.ValueKind}>"
        };
    }

    private static string DescribeString(string? s) =>
        s == null ? "null"
        : s.Length <= MaxScalarLength ? $"\"{s}\""
        : $"<string len={s.Length}>";
}

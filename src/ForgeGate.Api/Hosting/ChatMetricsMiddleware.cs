using ForgeGate.Application.Observability;

namespace ForgeGate.Api.Hosting;

/// <summary>Counts completed POST /v1/chat/completions responses (after the pipeline runs).</summary>
public sealed class ChatMetricsMiddleware
{
    private readonly RequestDelegate _next;

    public ChatMetricsMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        var count = IsChatCompletion(context.Request);
        await _next(context);
        if (!count) return;

        var code = context.Response.StatusCode;
        var success = code is >= 200 and < 300;
        ForgeGateMetrics.ChatCompletions.Add(1,
            new KeyValuePair<string, object?>("success", success),
            new KeyValuePair<string, object?>("status_class", code / 100));
    }

    private static bool IsChatCompletion(HttpRequest request) =>
        HttpMethods.IsPost(request.Method)
        && request.Path.StartsWithSegments("/v1/chat/completions", StringComparison.Ordinal);
}
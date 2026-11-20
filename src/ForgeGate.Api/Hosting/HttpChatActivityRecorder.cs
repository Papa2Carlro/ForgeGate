using ForgeGate.Application.Chat.Activity;
using ForgeGate.Application.Providers;
using ForgeGate.Domain.Providers;

namespace ForgeGate.Api.Hosting;

/// <summary>
/// Persists chat activity events, taking correlation (trace identifier) and tenant from the
/// current HTTP request. Best-effort: persistence failures are logged and never fail the request.
/// </summary>
public sealed class HttpChatActivityRecorder : IChatActivityRecorder
{
    private readonly IHttpContextAccessor _http;
    private readonly IActivityStore _store;
    private readonly ILogger<HttpChatActivityRecorder> _logger;

    public HttpChatActivityRecorder(
        IHttpContextAccessor http,
        IActivityStore store,
        ILogger<HttpChatActivityRecorder> logger)
    {
        _http = http;
        _store = store;
        _logger = logger;
    }

    public async Task RecordAsync(ChatActivity activity, CancellationToken cancellationToken = default)
    {
        var context = _http.HttpContext;
        var tenantId = context?.User.FindFirst("ForgeGate:TenantId")?.Value;
        try
        {
            await _store.AppendAsync(new ActivityEvent
            {
                Id = Guid.NewGuid().ToString(),
                OccurredAt = DateTimeOffset.UtcNow,
                ActivityType = activity.Type,
                ProviderId = activity.ProviderId,
                CorrelationId = context?.TraceIdentifier,
                Success = activity.Success,
                TenantId = tenantId,
                Detail = activity.Detail
            }, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to record {ActivityType} activity event", activity.Type);
        }
    }
}

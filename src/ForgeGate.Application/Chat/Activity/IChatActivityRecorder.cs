using ForgeGate.Domain.AgentGuard;
using ForgeGate.Domain.Providers;

namespace ForgeGate.Application.Chat.Activity;

/// <summary>Chat-level activity fact. Correlation, tenant, id and time are added by the recorder.</summary>
public sealed record ChatActivity(
    ActivityType Type,
    bool Success,
    string? ProviderId,
    string? Detail);

/// <summary>
/// Best-effort recorder for chat activity events. Implementations must never throw
/// (other than cancellation) and must never fail the chat request.
/// </summary>
public interface IChatActivityRecorder
{
    Task RecordAsync(ChatActivity activity, CancellationToken cancellationToken = default);
}

public sealed class NullChatActivityRecorder : IChatActivityRecorder
{
    public static readonly NullChatActivityRecorder Instance = new();
    public Task RecordAsync(ChatActivity activity, CancellationToken cancellationToken = default) => Task.CompletedTask;
}

/// <summary>Builds non-sensitive activity details. Never includes prompts, tool arguments or targets.</summary>
public static class ChatActivityFactory
{
    public static ChatActivity ProviderAttempt(ModelRoute route, bool success, ProviderFailure? failure)
    {
        var detail = $"logical={route.LogicalModelId.Value};native={route.ProviderNativeModelId}";
        if (!success && failure != null)
            detail += $";failure={failure.Category}";
        return new ChatActivity(ActivityType.ChatProviderAttempt, success, route.ProviderId.Value, Trim(detail));
    }

    public static ChatActivity GuardDecision(ModelRoute? route, AgentGuardResult result)
    {
        var detail = result.IsSuccess
            ? $"decision={result.Decision};capability={result.Capability}"
            : $"pipeline_failed;stage={result.FailureStage}";
        // Allow is a normal pass; Deny / approval / pipeline failure are recorded as Success=false.
        var success = result.IsSuccess && result.Decision == PolicyDecision.Allow;
        return new ChatActivity(ActivityType.AgentGuardDecision, success, route?.ProviderId.Value, Trim(detail));
    }

    private static string Trim(string s) => s.Length <= 512 ? s : s[..512];
}

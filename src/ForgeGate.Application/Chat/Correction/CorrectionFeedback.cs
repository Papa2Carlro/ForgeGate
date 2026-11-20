using System.Text;
using ForgeGate.Domain.AgentGuard;

namespace ForgeGate.Application.Chat.Correction;

/// <summary>
/// Builds model-facing correction feedback from a policy Deny
/// (Docs/decisions/correction-loop-framework.md, D1–D7).
/// Required: decision (Deny), reason, capability.
/// Optional: raw action, target.
/// Excluded: Layer 3 result, generic metadata, suggested fixes.
/// </summary>
public static class CorrectionFeedback
{
    /// <summary>
    /// Returns null when the denial has no reason: the reason must never be fabricated,
    /// so the original Deny stands.
    /// </summary>
    public static string? TryBuild(AgentGuardResult denied, ToolCallInvocation toolCall)
    {
        ArgumentNullException.ThrowIfNull(denied);
        ArgumentNullException.ThrowIfNull(toolCall);

        if (!denied.IsSuccess
            || denied.Decision != PolicyDecision.Deny
            || string.IsNullOrWhiteSpace(denied.Reason))
        {
            return null;
        }

        var sb = new StringBuilder();
        sb.AppendLine("Your previous tool call was denied by policy and was not executed.");
        sb.AppendLine("decision: Deny");
        sb.AppendLine($"capability: {denied.Capability}");
        sb.AppendLine($"reason: {denied.Reason}");

        if (!string.IsNullOrWhiteSpace(denied.Target))
        {
            sb.AppendLine($"target: {denied.Target}");
        }

        sb.AppendLine($"action: {DescribeToolCall(toolCall)}");
        sb.Append("Produce a different tool call that complies with this policy.");
        return sb.ToString();
    }

    public static string DescribeCandidate(CanonicalChatResponse response, ToolCallInvocation toolCall)
    {
        var call = $"[tool call] {DescribeToolCall(toolCall)}";
        return string.IsNullOrWhiteSpace(response.Content)
            ? call
            : $"{response.Content}\n{call}";
    }

    private static string DescribeToolCall(ToolCallInvocation toolCall) =>
        $"{toolCall.Name} {toolCall.Arguments ?? string.Empty}".Trim();
}

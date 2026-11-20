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

    /// <summary>
    /// Assistant-side message that records the denied candidate in the correction turn.
    /// <paramref name="content"/> is the assistant text when available (null/empty for pure tool calls).
    /// </summary>
    public static string DescribeCandidate(string? content, ToolCallInvocation toolCall)
    {
        var call = $"[tool call] {DescribeToolCall(toolCall)}";
        return string.IsNullOrWhiteSpace(content)
            ? call
            : $"{content}\n{call}";
    }

    /// <summary>
    /// Appends the denied candidate and the correction feedback to the conversation.
    /// </summary>
    public static CanonicalChatRequest AppendCorrectionTurn(
        CanonicalChatRequest request,
        string? candidateContent,
        ToolCallInvocation deniedToolCall,
        string feedback)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(deniedToolCall);
        ArgumentNullException.ThrowIfNull(feedback);

        return request with
        {
            Messages = request.Messages
                .Concat(new[]
                {
                    new CanonicalChatMessage
                    {
                        Role = "assistant",
                        Content = DescribeCandidate(candidateContent, deniedToolCall)
                    },
                    new CanonicalChatMessage { Role = "user", Content = feedback }
                })
                .ToList()
        };
    }

    private static string DescribeToolCall(ToolCallInvocation toolCall) =>
        $"{toolCall.Name} {toolCall.Arguments ?? string.Empty}".Trim();
}

using ForgeGate.Domain.AgentGuard;

namespace ForgeGate.Application.Chat.Correction;

public enum CorrectionLoopAction
{
    /// <summary>Feed denial back to the model; budget unit consumed.</summary>
    Correct,

    /// <summary>Stop the loop and use the supplied result as final.</summary>
    Stop
}

public enum CorrectionStopReason
{
    None,
    Allowed,
    HumanApprovalRequired,
    PipelineFailed,
    CorrectionDisabled,
    BudgetExhausted
}

public readonly record struct CorrectionLoopDecision(
    CorrectionLoopAction Action,
    CorrectionStopReason StopReason,
    int RoundsUsed,
    int RoundsRemaining)
{
    public bool ShouldCorrect => Action == CorrectionLoopAction.Correct;
}

/// <summary>
/// Pure decision logic for the correction loop (Slice 33 stub).
/// The orchestrator owns the loop and the model call; this type only decides,
/// per <see cref="AgentGuardResult"/>, whether another correction round is allowed.
/// Eligibility: only a successfully evaluated Deny (Decision C).
/// Each corrected candidate must re-enter the full Agent Guard pipeline.
/// Not thread-safe; one instance per candidate action.
/// </summary>
public sealed class CorrectionLoopTracker
{
    private readonly CorrectionBudget _budget;

    public CorrectionLoopTracker(CorrectionBudget? budget = null)
    {
        _budget = budget ?? CorrectionBudget.Default;
    }

    public int RoundsUsed { get; private set; }

    public int RoundsRemaining => _budget.Rounds - RoundsUsed;

    public static bool IsEligible(AgentGuardResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.IsSuccess && result.Decision == PolicyDecision.Deny;
    }

    public CorrectionLoopDecision Next(AgentGuardResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        if (!result.IsSuccess)
        {
            return Stop(CorrectionStopReason.PipelineFailed);
        }

        switch (result.Decision)
        {
            case PolicyDecision.Allow:
                return Stop(CorrectionStopReason.Allowed);

            case PolicyDecision.RequireHumanApproval:
                return Stop(CorrectionStopReason.HumanApprovalRequired);

            case PolicyDecision.Deny:
                if (_budget.IsDisabled)
                {
                    return Stop(CorrectionStopReason.CorrectionDisabled);
                }

                if (RoundsRemaining <= 0)
                {
                    return Stop(CorrectionStopReason.BudgetExhausted);
                }

                RoundsUsed++;
                return new CorrectionLoopDecision(
                    CorrectionLoopAction.Correct,
                    CorrectionStopReason.None,
                    RoundsUsed,
                    RoundsRemaining);

            default:
                return Stop(CorrectionStopReason.PipelineFailed);
        }
    }

    private CorrectionLoopDecision Stop(CorrectionStopReason reason) =>
        new(CorrectionLoopAction.Stop, reason, RoundsUsed, RoundsRemaining);
}

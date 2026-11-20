using ForgeGate.Application.Chat.Correction;
using ForgeGate.Domain.AgentGuard;

namespace ForgeGate.Application.Tests.Chat.Correction;

public class CorrectionLoopTrackerTests
{
    private static AgentGuardResult Deny() =>
        AgentGuardResult.Success(PolicyDecision.Deny, default, "/x", reason: "denied");

    private static AgentGuardResult Allow() =>
        AgentGuardResult.Success(PolicyDecision.Allow, default, "/x");

    private static AgentGuardResult Human() =>
        AgentGuardResult.Success(PolicyDecision.RequireHumanApproval, default, "/x");

    [Fact]
    public void Budget_Default_IsThree_AndWithinRecommendedRange()
    {
        Assert.Equal(3, CorrectionBudget.Default.Rounds);
        Assert.True(CorrectionBudget.Default.IsWithinRecommendedRange);
    }

    [Fact]
    public void Budget_Negative_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new CorrectionBudget(-1));
    }

    [Fact]
    public void Budget_AboveRecommendedMax_IsAllowed_ButOutsideRange()
    {
        var budget = new CorrectionBudget(CorrectionBudget.RecommendedMax + 1);
        Assert.False(budget.IsWithinRecommendedRange);
    }

    [Fact]
    public void Deny_WithBudget_Corrects_AndConsumesOneUnit()
    {
        var tracker = new CorrectionLoopTracker(new CorrectionBudget(2));

        var decision = tracker.Next(Deny());

        Assert.True(decision.ShouldCorrect);
        Assert.Equal(1, decision.RoundsUsed);
        Assert.Equal(1, decision.RoundsRemaining);
    }

    [Fact]
    public void RepeatedDeny_StopsWhenBudgetExhausted()
    {
        var tracker = new CorrectionLoopTracker(new CorrectionBudget(2));

        Assert.True(tracker.Next(Deny()).ShouldCorrect);
        Assert.True(tracker.Next(Deny()).ShouldCorrect);
        var last = tracker.Next(Deny());

        Assert.False(last.ShouldCorrect);
        Assert.Equal(CorrectionStopReason.BudgetExhausted, last.StopReason);
        Assert.Equal(2, last.RoundsUsed);
    }

    [Fact]
    public void ZeroBudget_DisablesCorrection()
    {
        var tracker = new CorrectionLoopTracker(CorrectionBudget.Disabled);

        var decision = tracker.Next(Deny());

        Assert.False(decision.ShouldCorrect);
        Assert.Equal(CorrectionStopReason.CorrectionDisabled, decision.StopReason);
        Assert.Equal(0, decision.RoundsUsed);
    }

    [Fact]
    public void Allow_Stops_WithoutConsumingBudget()
    {
        var tracker = new CorrectionLoopTracker();

        var decision = tracker.Next(Allow());

        Assert.False(decision.ShouldCorrect);
        Assert.Equal(CorrectionStopReason.Allowed, decision.StopReason);
        Assert.Equal(0, tracker.RoundsUsed);
    }

    [Fact]
    public void RequireHumanApproval_Stops_WithoutConsumingBudget()
    {
        var tracker = new CorrectionLoopTracker();

        var decision = tracker.Next(Human());

        Assert.False(decision.ShouldCorrect);
        Assert.Equal(CorrectionStopReason.HumanApprovalRequired, decision.StopReason);
        Assert.Equal(0, tracker.RoundsUsed);
    }

    [Fact]
    public void PipelineFailures_AreNotEligible_AndStop()
    {
        var failures = new[]
        {
            AgentGuardResult.NormalizationFailed("raw", "bad"),
            AgentGuardResult.TranslationFailed("cap", "bad"),
            AgentGuardResult.PolicyEvaluationFailed("cap", "bad")
        };

        foreach (var failure in failures)
        {
            var tracker = new CorrectionLoopTracker();

            Assert.False(CorrectionLoopTracker.IsEligible(failure));
            var decision = tracker.Next(failure);

            Assert.False(decision.ShouldCorrect);
            Assert.Equal(CorrectionStopReason.PipelineFailed, decision.StopReason);
            Assert.Equal(0, tracker.RoundsUsed);
        }
    }

    [Fact]
    public void IsEligible_OnlyForSuccessfulDeny()
    {
        Assert.True(CorrectionLoopTracker.IsEligible(Deny()));
        Assert.False(CorrectionLoopTracker.IsEligible(Allow()));
        Assert.False(CorrectionLoopTracker.IsEligible(Human()));
    }

    [Fact]
    public void DenyThenAllow_ExitsLoopWithAllowed()
    {
        var tracker = new CorrectionLoopTracker(new CorrectionBudget(3));

        Assert.True(tracker.Next(Deny()).ShouldCorrect);
        var final = tracker.Next(Allow());

        Assert.Equal(CorrectionStopReason.Allowed, final.StopReason);
        Assert.Equal(1, final.RoundsUsed);
    }

    [Fact]
    public void NullTrackerBudget_UsesDefault()
    {
        var tracker = new CorrectionLoopTracker();
        Assert.Equal(CorrectionBudget.DefaultRounds, tracker.RoundsRemaining);
    }
}

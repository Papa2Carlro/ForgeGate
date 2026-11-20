namespace ForgeGate.Application.Chat.Correction;

/// <summary>
/// Finite retry budget for the orchestration-layer correction loop
/// (Docs/decisions/correction-loop-framework.md, Decision B).
///
/// One unit = one correction attempt after a <c>Deny</c>. The initial
/// (non-corrected) evaluation is not counted.
/// A budget of 0 disables correction: a Deny is returned immediately.
/// </summary>
public sealed record CorrectionBudget
{
    public const int RecommendedMin = 1;
    public const int RecommendedMax = 5;
    public const int DefaultRounds = 3;

    public static readonly CorrectionBudget Default = new(DefaultRounds);
    public static readonly CorrectionBudget Disabled = new(0);

    public CorrectionBudget(int rounds)
    {
        if (rounds < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(rounds), rounds, "Correction budget must be a finite non-negative integer.");
        }

        Rounds = rounds;
    }

    public int Rounds { get; }

    public bool IsDisabled => Rounds == 0;

    /// <summary>
    /// Guidance only: a configured budget above <see cref="RecommendedMax"/> is
    /// permitted (still finite) but outside the recommended range.
    /// </summary>
    public bool IsWithinRecommendedRange =>
        Rounds >= RecommendedMin && Rounds <= RecommendedMax;
}

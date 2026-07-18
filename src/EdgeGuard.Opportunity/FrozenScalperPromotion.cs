using EdgeGuard.Opportunity.ForwardProof;

namespace EdgeGuard.Opportunity;

/// <summary>
/// Live-only routing for the sealed frozen Scalper (U_VwapReclaim_all). Does not alter detector thresholds.
/// </summary>
public static class FrozenScalperPromotion
{
    public const string HypothesisId = "U_VwapReclaim_all";
    public const string NormalizedRules = "Pattern=VwapReclaim";

    public static bool MatchesFrozenBinding(OpportunityCandidate candidate) =>
        candidate.PatternId == OpportunityPatternId.VwapReclaim
        && string.Equals(
            candidate.ConfigurationHash,
            ForwardProofConstants.ScalperConfigHash,
            StringComparison.OrdinalIgnoreCase);

    public static bool IsLivePromotable(
        OpportunityCandidate candidate,
        TradingMode mode,
        bool isHistoricalResearch) =>
        !isHistoricalResearch
        && mode == TradingMode.OpportunityEngine
        && MatchesFrozenBinding(candidate)
        && candidate.Status is not (OpportunityStatus.Rejected or OpportunityStatus.Blocked)
        && candidate.Eligibility?.IsTradeableRankEligible == true;
}

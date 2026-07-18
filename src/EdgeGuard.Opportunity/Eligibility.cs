using EdgeGuard.Analytics;

namespace EdgeGuard.Opportunity;

public sealed class OpportunityEligibilityResult
{
    public bool IsTradeableRankEligible { get; init; }
    public int RequiredMet { get; init; }
    public int RequiredTotal { get; init; }
    public int OptionalMet { get; init; }
    public List<string> Reasons { get; init; } = [];
    public string SetupProgressLabel { get; init; } = string.Empty;
}

public static class OpportunityEligibility
{
    public static decimal ResolveMaxRiskPoints(OpportunityEngineConfig config, string? instrument)
    {
        var family = FuturesPointValues.DollarsPerPoint(instrument);
        if (family == FuturesPointValues.NqDollarsPerPoint && config.MaxRiskPointsNq is > 0)
            return config.MaxRiskPointsNq.Value;
        if (family == FuturesPointValues.MnqDollarsPerPoint && config.MaxRiskPointsMnq is > 0)
            return config.MaxRiskPointsMnq.Value;
        return config.MaxRiskPoints ?? 40m;
    }

    public static bool IsContinuationPattern(OpportunityPatternId id) =>
        id is OpportunityPatternId.TrendPullbackContinuation
            or OpportunityPatternId.VwapReclaim
            or OpportunityPatternId.RangeBreakoutRetest
            or OpportunityPatternId.CompressionExpansion;

    public static bool IsReversalPattern(OpportunityPatternId id) =>
        id is OpportunityPatternId.FailedBreakoutReversal or OpportunityPatternId.VwapRejection;

    public static void ApplyDirectionalCompatibility(
        OpportunityPatternId patternId,
        OpportunityDirection direction,
        OpportunityEvaluationContext ctx,
        List<string> rejections)
    {
        if (direction == OpportunityDirection.Neutral)
            return;

        var wantsLong = direction == OpportunityDirection.Long;
        var adverse = wantsLong
            ? ctx.Direction15m == MarketDirectionObservation.Downward
            : ctx.Direction15m == MarketDirectionObservation.Upward;
        var aligned = wantsLong
            ? ctx.Direction15m == MarketDirectionObservation.Upward
            : ctx.Direction15m == MarketDirectionObservation.Downward;

        if (IsContinuationPattern(patternId) && adverse)
        {
            rejections.Add(
                $"Rejected: direction incompatible — {patternId} {direction} vs broader {ctx.Direction15m}.");
        }

        if (IsReversalPattern(patternId) && aligned && ctx.Condition != MarketConditionObservation.Ranging)
        {
            // Reversals may still build against trend; do not hard-reject solely for alignment.
        }
    }

    public static List<string> CollectStructuralRiskRejections(
        OpportunityCandidate candidate,
        OpportunityEvaluationContext ctx)
    {
        var rejects = new List<string>();
        var cfg = ctx.Config;
        var levels = candidate.Levels;
        var risk = candidate.Risk;

        if (levels.TriggerPrice is null || levels.StopReference is null)
            return rejects;

        if (!IsFinite(levels.TriggerPrice) || !IsFinite(levels.StopReference)
            || (levels.Target1 is not null && !IsFinite(levels.Target1))
            || (levels.Target2 is not null && !IsFinite(levels.Target2)))
        {
            rejects.Add("Rejected: levels contain invalid or non-finite numbers.");
            return rejects;
        }

        var entryMid = levels.EntryZoneLow is not null && levels.EntryZoneHigh is not null
            ? (levels.EntryZoneLow.Value + levels.EntryZoneHigh.Value) / 2m
            : levels.TriggerPrice.Value;

        if (candidate.Direction == OpportunityDirection.Long && levels.StopReference >= entryMid)
            rejects.Add("Rejected: stop is on the wrong side of entry (long).");
        if (candidate.Direction == OpportunityDirection.Short && levels.StopReference <= entryMid)
            rejects.Add("Rejected: stop is on the wrong side of entry (short).");

        if (levels.Target1 is not null)
        {
            if (candidate.Direction == OpportunityDirection.Long && levels.Target1 <= entryMid)
                rejects.Add("Rejected: target is on the wrong side of entry (long).");
            if (candidate.Direction == OpportunityDirection.Short && levels.Target1 >= entryMid)
                rejects.Add("Rejected: target is on the wrong side of entry (short).");
        }

        var riskPts = risk.RiskPoints ?? Math.Abs(entryMid - levels.StopReference.Value);
        if (riskPts <= 0)
            rejects.Add("Rejected: risk is zero or negative.");

        var maxRisk = ResolveMaxRiskPoints(cfg, ctx.Instrument);
        if (riskPts > maxRisk)
            rejects.Add($"Rejected: required stop distance exceeds the configured maximum ({riskPts:0.##} > {maxRisk:0.##} points).");

        if (ctx.Atr5 is > 0)
        {
            var atrMult = riskPts / ctx.Atr5.Value;
            if (atrMult > cfg.MaxRiskAtrMultiple)
                rejects.Add($"Rejected: stop distance exceeds configured ATR multiple ({atrMult:0.##}× > {cfg.MaxRiskAtrMultiple:0.##}×).");

            if (ctx.Last is not null)
            {
                var triggerDist = Math.Abs(ctx.Last.Value - levels.TriggerPrice.Value) / ctx.Atr5.Value;
                if (triggerDist > cfg.MaxTriggerDistanceAtrMultiple)
                    rejects.Add($"Rejected: trigger is too far from current price ({triggerDist:0.##}× ATR).");
            }

            var width = Math.Abs((levels.StopReference.Value) - levels.TriggerPrice.Value) / ctx.Atr5.Value;
            if (width > cfg.MaxStructureWidthAtrMultiple)
                rejects.Add($"Rejected: structure width exceeds ATR multiple ({width:0.##}×).");
        }

        if (risk.RewardToRiskT1 is not null && risk.RewardToRiskT1 < cfg.MinRewardToRisk)
            rejects.Add($"Rejected: reward-to-risk below minimum ({risk.RewardToRiskT1:0.##} < {cfg.MinRewardToRisk:0.##}).");

        return rejects;
    }

    public static OpportunityEligibilityResult EvaluateRankEligibility(
        OpportunityCandidate candidate,
        OpportunityEvaluationContext ctx)
    {
        var reasons = new List<string>();
        var required = candidate.Conditions.Where(c => c.Required).ToList();
        var requiredMet = required.Count(c => c.Met);
        var requiredTotal = Math.Max(1, required.Count);
        var optionalMet = candidate.Conditions.Count(c => !c.Required && c.Met);

        if (candidate.Status is OpportunityStatus.Rejected or OpportunityStatus.Blocked)
            reasons.Add($"status is {candidate.Status}");
        if (candidate.DataFreshness == "stale")
            reasons.Add("data is stale");
        if (candidate.Score.Total < ctx.Config.MinimumRuleAlignmentForRanking)
            reasons.Add($"rule alignment {candidate.Score.Total} below ranking minimum {ctx.Config.MinimumRuleAlignmentForRanking}");
        if (requiredMet < ctx.Config.MinimumRequiredConditionsForRanking)
            reasons.Add($"only {requiredMet} required conditions met (need {ctx.Config.MinimumRequiredConditionsForRanking})");
        if (candidate.RejectionReasons.Count > 0)
            reasons.AddRange(candidate.RejectionReasons);
        if (candidate.Levels.LevelsStale)
            reasons.Add("levels are stale");

        var eligible = reasons.Count == 0
            && candidate.Status is OpportunityStatus.ReadyCandidate
                or OpportunityStatus.TriggerPending
                or OpportunityStatus.Building
                or OpportunityStatus.Watching;

        // Watching with almost no progress is observed-only, not tradeable ranking pool.
        if (eligible && candidate.Status == OpportunityStatus.Watching && requiredMet < 2)
        {
            eligible = false;
            reasons.Add("watching with insufficient structure");
        }

        return new OpportunityEligibilityResult
        {
            IsTradeableRankEligible = eligible,
            RequiredMet = requiredMet,
            RequiredTotal = requiredTotal,
            OptionalMet = optionalMet,
            Reasons = reasons,
            SetupProgressLabel = $"{requiredMet} of {requiredTotal} required conditions satisfied"
        };
    }

    private static bool IsFinite(decimal? v)
    {
        if (v is null) return false;
        var d = (double)v.Value;
        return !double.IsNaN(d) && !double.IsInfinity(d);
    }
}

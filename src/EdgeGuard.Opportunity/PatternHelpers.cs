using EdgeGuard.Analytics;
using EdgeGuard.Opportunity.Research;
using EdgeGuard.Opportunity.Research.Contracts;

namespace EdgeGuard.Opportunity;

internal static class PatternHelpers
{
    public static string NameOf(OpportunityPatternId id) => id switch
    {
        OpportunityPatternId.TrendPullbackContinuation => "Trend Pullback Continuation",
        OpportunityPatternId.VwapReclaim => "VWAP Reclaim",
        OpportunityPatternId.VwapRejection => "VWAP Rejection",
        OpportunityPatternId.RangeBreakoutRetest => "Range Breakout and Retest",
        OpportunityPatternId.FailedBreakoutReversal => "Failed Breakout Reversal",
        OpportunityPatternId.CompressionExpansion => "Compression Expansion",
        _ => id.ToString()
    };

    public static OpportunityCondition Cond(string id, string label, bool met, bool required = true, bool unavailable = false, string? detail = null) =>
        new()
        {
            Id = id,
            Label = label,
            Met = met,
            Required = required,
            Unavailable = unavailable,
            Detail = detail
        };

    public static int MesScore(OpportunityEvaluationContext ctx, OpportunityEngineConfig cfg, OpportunityDirection dir)
    {
        return ctx.ConfirmationAgreement switch
        {
            ConfirmationAgreement.Agrees => cfg.ScoreMes,
            ConfirmationAgreement.Unavailable => cfg.ScoreMes / 2,
            ConfirmationAgreement.Mixed => cfg.ScoreMes / 3,
            ConfirmationAgreement.Disagrees => 0,
            _ => 0
        };
    }

    public static int VolumeScore(OpportunityEvaluationContext ctx, OpportunityEngineConfig cfg)
    {
        if (ctx.Activity == MarketActivityObservation.VeryActive) return cfg.ScoreVolume;
        if (ctx.Activity == MarketActivityObservation.Normal) return (cfg.ScoreVolume * 8) / 10;
        if (ctx.RelativeVolume is >= 1.0m) return (cfg.ScoreVolume * 7) / 10;
        if (ctx.Activity == MarketActivityObservation.Quiet) return cfg.ScoreVolume / 3;
        if (ctx.Activity == MarketActivityObservation.Unavailable) return cfg.ScoreVolume / 2;
        return cfg.ScoreVolume / 2;
    }

    public static OpportunityLevels BuildLevels(
        OpportunityDirection dir,
        decimal trigger,
        decimal stop,
        OpportunityEngineConfig cfg,
        OpportunityEvaluationContext ctx,
        bool stale)
    {
        var buf = OpportunityFeatures.BufferPoints(ctx, cfg.TriggerBufferTicks);
        var entryLow = dir == OpportunityDirection.Long ? trigger : trigger - buf;
        var entryHigh = dir == OpportunityDirection.Long ? trigger + buf : trigger;
        var risk = Math.Abs(trigger - stop);
        if (risk <= 0) risk = ctx.Atr5 ?? 1m;
        var t1 = dir == OpportunityDirection.Long
            ? trigger + risk * cfg.Target1R
            : trigger - risk * cfg.Target1R;
        var t2 = dir == OpportunityDirection.Long
            ? trigger + risk * cfg.Target2R
            : trigger - risk * cfg.Target2R;
        return new OpportunityLevels
        {
            TriggerPrice = RoundTick(trigger, ctx),
            EntryZoneLow = RoundTick(Math.Min(entryLow, entryHigh), ctx),
            EntryZoneHigh = RoundTick(Math.Max(entryLow, entryHigh), ctx),
            StopReference = RoundTick(stop, ctx),
            Target1 = RoundTick(t1, ctx),
            Target2 = RoundTick(t2, ctx),
            LevelsStale = stale
        };
    }

    public static decimal RoundTick(decimal price, OpportunityEvaluationContext ctx)
    {
        var tick = ctx.TickSize is > 0 ? ctx.TickSize.Value : FuturesPointValues.TickSizePoints;
        return Math.Round(price / tick, MidpointRounding.AwayFromZero) * tick;
    }

    public static ResearchLabel ResolveResearch(
        OpportunityEvaluationContext ctx,
        OpportunityStatus status,
        string configHash,
        OpportunityPatternId patternId,
        OpportunityDirection direction)
    {
        if (status is OpportunityStatus.Blocked)
            return ResearchLabel.ResearchBlocked;
        if (status is OpportunityStatus.Rejected)
            return ResearchLabel.ResearchRejected;

        var profiles = ctx.ResearchProfiles;
        var match = profiles is null || profiles.Count == 0
            ? null
            : LiveResearchProfileCatalog.FindExact(
                profiles,
                patternId.ToString(),
                direction.ToString(),
                configHash,
                ctx.TradingMode.ToString());

        if (match is null)
        {
            if (status is OpportunityStatus.ReadyCandidate or OpportunityStatus.TriggerPending
                or OpportunityStatus.Building)
                return ResearchLabel.ObservedPattern;
            return ResearchLabel.UnvalidatedResearchCandidate;
        }

        if (match.ValidatedActivation || match.PromotionStatus == ResearchPromotionStatus.Validated)
            return ResearchLabel.ValidatedCandidate;
        if (match.HumanApprovedResearchSupported || match.PromotionStatus == ResearchPromotionStatus.ResearchSupported)
            return ResearchLabel.ResearchSupportedCandidate;
        if (match.PromotionStatus is ResearchPromotionStatus.Preliminary or ResearchPromotionStatus.Demoted
            || match.DatasetBreadth is DatasetBreadthLabel.Insufficient
                or DatasetBreadthLabel.PipelineOnly
                or DatasetBreadthLabel.Preliminary)
            return ResearchLabel.PreliminaryResearchCandidate;
        if (match.NetExpectancyR is < 0)
            return ResearchLabel.ObservedPattern;
        return ResearchLabel.PreliminaryResearchCandidate;
    }

    public static OpportunityStatus DeriveStatus(
        IReadOnlyList<OpportunityCondition> conditions,
        IReadOnlyList<string> hardBlocks,
        IReadOnlyList<string> rejections,
        bool triggerMet,
        bool structureBuilding)
    {
        if (hardBlocks.Count > 0) return OpportunityStatus.Blocked;
        if (rejections.Count > 0) return OpportunityStatus.Rejected;

        var required = conditions.Where(c => c.Required).ToList();
        var unmetRequired = required.Where(c => !c.Met && !c.Unavailable).ToList();
        var unavailableRequired = required.Where(c => c.Unavailable).ToList();

        if (triggerMet && unmetRequired.Count == 0 && unavailableRequired.Count == 0)
            return OpportunityStatus.ReadyCandidate;
        if (structureBuilding && !triggerMet && unmetRequired.Count <= 2)
            return OpportunityStatus.TriggerPending;
        if (structureBuilding || required.Count(c => c.Met) >= 2)
            return OpportunityStatus.Building;
        return OpportunityStatus.Watching;
    }

    public static OpportunityCandidate Finalize(
        OpportunityPatternId patternId,
        OpportunityDirection direction,
        OpportunityEvaluationContext ctx,
        List<OpportunityCondition> conditions,
        OpportunityScoreBreakdown score,
        OpportunityLevels? levels,
        List<string> hardBlocks,
        List<string> rejections,
        bool triggerMet,
        bool structureBuilding,
        string explanation,
        string? invalidation,
        IEnumerable<string>? timeline = null)
    {
        var status = DeriveStatus(conditions, hardBlocks, rejections, triggerMet, structureBuilding);
        levels ??= new OpportunityLevels { LevelsStale = OpportunityFeatures.PrimariesStale(ctx) };
        if (OpportunityFeatures.PrimariesStale(ctx) || ctx.PipeStale)
        {
            status = OpportunityStatus.Blocked;
            levels.LevelsStale = true;
            if (!hardBlocks.Contains("Primary multi-timeframe series are stale.") && OpportunityFeatures.PrimariesStale(ctx))
                hardBlocks = hardBlocks.Append("Primary multi-timeframe series are stale.").ToList();
        }

        var risk = levels.TriggerPrice is null
            ? new OpportunityRisk { ContractSizingNote = "Levels incomplete." }
            : FuturesRiskCalculator.Calculate(direction, levels, ctx.Config, ctx.Instrument);

        OpportunityEligibility.ApplyDirectionalCompatibility(patternId, direction, ctx, rejections);

        // Draft candidate for structural risk checks
        var draft = new OpportunityCandidate
        {
            PatternId = patternId,
            Direction = direction,
            Status = status,
            Levels = levels,
            Risk = risk,
            Conditions = conditions,
            RejectionReasons = rejections.ToList()
        };
        foreach (var r in OpportunityEligibility.CollectStructuralRiskRejections(draft, ctx))
        {
            if (!rejections.Contains(r))
                rejections.Add(r);
        }

        // Hard data blocks win over soft rejections.
        if (status != OpportunityStatus.Blocked && rejections.Count > 0)
            status = OpportunityStatus.Rejected;

        if (status == OpportunityStatus.ReadyCandidate
            && (risk.RewardToRiskT1 is null || risk.RewardToRiskT1 < ctx.Config.MinRewardToRisk))
        {
            status = OpportunityStatus.Rejected;
            rejections.Add("Rejected: reward-to-risk below configured minimum.");
        }

        if (status is OpportunityStatus.ReadyCandidate or OpportunityStatus.TriggerPending or OpportunityStatus.Building
            && (levels.StopReference is null || levels.TriggerPrice is null
                || Math.Abs(levels.TriggerPrice.Value - levels.StopReference.Value) <= 0))
        {
            status = OpportunityStatus.Rejected;
            rejections.Add("Rejected: stop distance is invalid.");
        }

        if (status != OpportunityStatus.Blocked && rejections.Count > 0)
            status = OpportunityStatus.Rejected;

        // Candidate strategy identity must be the engine configuration hash (frozen sealed identity).
        // Mode-wrapper hash remains on TradingModeConfig / snapshot TradingModeConfigHash — not here.
        var hash = ctx.Config.ComputeConfigurationHash();
        var completed = conditions.Where(c => c.Met).Select(c => c.Label).ToList();
        var missing = conditions.Where(c => !c.Met).Select(c =>
            c.Unavailable ? c.Label + " (unavailable)" : c.Label).ToList();
        var failed = conditions.Where(c => !c.Met && !c.Unavailable && c.Required).Select(c => c.Label).ToList();

        var candidate = new OpportunityCandidate
        {
            Id = $"{patternId}-{direction}-{hash[..8]}".ToLowerInvariant(),
            PatternId = patternId,
            PatternName = NameOf(patternId),
            PatternVersion = OpportunityVersions.PatternSetVersion,
            Direction = direction,
            Status = status,
            Score = score,
            Levels = levels,
            Risk = risk,
            Conditions = conditions,
            CompletedConditions = completed,
            MissingConditions = missing,
            RejectionReasons = rejections.Distinct().ToList(),
            BlockingReasons = hardBlocks.ToList(),
            SetupStartUtc = ctx.NowUtc,
            LastEvaluatedUtc = ctx.NowUtc,
            SourceBarUtc = ctx.LatestCompleted1mEndUtc,
            DataFreshness = OpportunityFeatures.PrimariesStale(ctx) || ctx.PipeStale
                ? "stale"
                : OpportunityFeatures.PrimariesHealthy(ctx) ? "fresh" : "degraded",
            ResearchLabel = ResolveResearch(ctx, status, hash, patternId, direction),
            Explanation = explanation,
            PrimaryMissingReason = missing.FirstOrDefault() ?? failed.FirstOrDefault(),
            InvalidationCondition = invalidation,
            Timeline = timeline?.ToList() ?? [],
            ConfigurationHash = hash,
            DistanceFromPricePoints = ctx.Last is not null && levels.TriggerPrice is not null
                ? Math.Abs(ctx.Last.Value - levels.TriggerPrice.Value)
                : null
        };

        candidate.Eligibility = OpportunityEligibility.EvaluateRankEligibility(candidate, ctx);
        candidate.SetupProgressLabel = candidate.Eligibility.SetupProgressLabel;
        return candidate;
    }
}

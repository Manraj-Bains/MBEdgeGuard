using EdgeGuard.Analytics;

namespace EdgeGuard.Opportunity.FrozenLiveDebug;

/// <summary>
/// Single authoritative evaluation-state function for live and offline replay.
/// Both paths must produce identical rejection stage/code for the same engine snapshot + context.
/// </summary>
public static class FrozenEvaluationClassifier
{
    public sealed class Input
    {
        public required OpportunityEngineSnapshot Snap { get; init; }
        public required OpportunityEvaluationContext Ctx { get; init; }
        public required OpportunityDirection Direction { get; init; }
        public required string RuntimeConfigHash { get; init; }
        public bool DataHealthy { get; init; } = true;
        public DateTimeOffset? MesBarUtc { get; init; }
        public string? MesHealth { get; init; }
        public string? MesCoverageState { get; init; }
        public int? MesAgeSeconds { get; init; }
        public bool ConfirmationUsingExactMinute { get; init; }
        public bool ConfirmationUsingPriorMinute { get; init; }
        /// <summary>When set, used as record timestamp (replay uses bar time).</summary>
        public DateTimeOffset? TimestampUtc { get; init; }
    }

    public static FrozenEvaluationRecord Classify(Input input)
    {
        var ctx = input.Ctx;
        var dir = input.Direction;
        var snap = input.Snap;

        // Warm-up mirrors engine hard-block: ContextReady is authoritative for live/replay parity.
        var warmupReady = ctx.ContextReady;

        var rec = new FrozenEvaluationRecord
        {
            TimestampUtc = input.TimestampUtc ?? DateTimeOffset.UtcNow,
            MnqBarUtc = ctx.LatestCompleted1mEndUtc,
            MesBarUtc = input.MesBarUtc,
            ConfigHash = input.RuntimeConfigHash,
            WarmupReady = warmupReady,
            SessionAllowed = true,
            DataHealthy = input.DataHealthy,
            MnqBarAvailable = ctx.LatestCompleted1mClose is not null && ctx.LatestCompleted1mEndUtc is not null,
            MesBarAvailable = input.MesBarUtc is not null
                              || ctx.ConfirmationAgreement != ConfirmationAgreement.Unavailable
                              || !string.IsNullOrEmpty(ctx.SeriesHealthConf1m),
            Vwap = ctx.Vwap,
            Atr5 = ctx.Atr5,
            TrendEfficiency15m = ctx.TrendEfficiency15m,
            VwapCrossings = ctx.VwapCrossings,
            ConfirmationAgreement = ctx.ConfirmationAgreement.ToString(),
            Direction = dir.ToString(),
            TradingMode = ctx.TradingMode.ToString(),
            HomeStatus = snap.Decision?.HomeStatus ?? snap.PrimaryStatusLabel,
            MesCoverageState = input.MesCoverageState,
            MesAgeSeconds = input.MesAgeSeconds,
            ConfirmationUsingExactMinute = input.ConfirmationUsingExactMinute,
            ConfirmationUsingPriorMinute = input.ConfirmationUsingPriorMinute,
            DirectionalEvaluation = true
        };

        if (!string.Equals(input.RuntimeConfigHash, FrozenLiveDebugConstants.FrozenConfigHash, StringComparison.OrdinalIgnoreCase))
            return Fail(rec, "config", FrozenLiveDebugConstants.Reason.ConfigHashMismatch,
                $"runtime config hash {input.RuntimeConfigHash} != frozen {FrozenLiveDebugConstants.FrozenConfigHash}");

        if (ctx.TradingMode != TradingMode.OpportunityEngine)
            return Fail(rec, "mode", FrozenLiveDebugConstants.Reason.WrongTradingMode,
                $"trading mode {ctx.TradingMode}");

        if (!rec.MnqBarAvailable)
            return Fail(rec, "bar", FrozenLiveDebugConstants.Reason.NoMnqBar, "no completed MNQ 1m close/end");

        if (!input.DataHealthy)
            return Fail(rec, "data", FrozenLiveDebugConstants.Reason.DataUnhealthy, "pipe stale or data unhealthy");

        // Coverage diagnostics — do not rewrite strategy confirmation rules.
        // Missing/stale/misaligned are recorded when confirmation cannot be used.
        // Never treat a future MES bar (MNQ lag) as MES_CONFIRMATION_STALE.
        var coverage = input.MesCoverageState;
        if (string.Equals(coverage, FrozenLiveDebugConstants.MesState.MnqCompletedBarLagging, StringComparison.OrdinalIgnoreCase))
            return Fail(rec, "mnq-coverage", FrozenLiveDebugConstants.Reason.MnqCompletedBarLagging,
                $"MNQ LatestCompleted lags market/MES (mesAge not applicable; mesEnd={input.MesBarUtc:o})");
        if (string.Equals(coverage, FrozenLiveDebugConstants.MesState.StaleMes, StringComparison.OrdinalIgnoreCase)
            && ctx.ConfirmationAgreement == ConfirmationAgreement.Unavailable)
            return Fail(rec, "mes-coverage", FrozenLiveDebugConstants.Reason.MesConfirmationStale,
                $"MES confirmation age={input.MesAgeSeconds}s");
        if (string.Equals(coverage, FrozenLiveDebugConstants.MesState.MisalignedMes, StringComparison.OrdinalIgnoreCase)
            && ctx.ConfirmationAgreement == ConfirmationAgreement.Unavailable)
            return Fail(rec, "mes-coverage", FrozenLiveDebugConstants.Reason.MesConfirmationMisaligned,
                "MES completed bar timestamp not aligned to MNQ minute");
        if (string.Equals(coverage, FrozenLiveDebugConstants.MesState.MissingMes, StringComparison.OrdinalIgnoreCase)
            && ctx.ConfirmationAgreement == ConfirmationAgreement.Unavailable)
            return Fail(rec, "mes-coverage", FrozenLiveDebugConstants.Reason.MesConfirmationMissing,
                "no aligned completed MES 1m bar for this MNQ minute");

        var cand = snap.All.FirstOrDefault(c =>
            c.PatternId == OpportunityPatternId.VwapReclaim && c.Direction == dir);

        if (cand is null)
            return Fail(rec, "detector", FrozenLiveDebugConstants.Reason.EvaluatedNoCandidate,
                "VwapReclaim not present in EvaluateAll output");

        rec.CandidateObjectCreated = true;
        rec.CandidateId = cand.Id;
        rec.StructureId = $"{cand.Id}|{ctx.LatestCompleted1mEndUtc:O}|{dir}";
        rec.CandidateStatus = cand.Status.ToString();
        rec.Entry = cand.Levels.TriggerPrice ?? cand.Levels.EntryZoneLow;
        rec.Stop = cand.Levels.StopReference;
        rec.Target1 = cand.Levels.Target1;
        rec.RewardToRisk = cand.Risk.RewardToRiskT1;

        var reclaim = (ctx.VwapCrossings is >= 1)
                      && ctx.LatestCompleted1mClose is not null
                      && ctx.Vwap is not null
                      && (dir == OpportunityDirection.Long
                          ? ctx.LatestCompleted1mClose > ctx.Vwap
                          : ctx.LatestCompleted1mClose < ctx.Vwap);
        rec.ReclaimCondition = reclaim;
        rec.ConfirmationCondition = ctx.ConfirmationAgreement != ConfirmationAgreement.Disagrees;
        rec.DetectorMatch = reclaim;

        // Hard blocks from engine — map warm-up explicitly (parity with live ContextReady).
        if (cand.Status is OpportunityStatus.Blocked)
        {
            var why = cand.BlockingReasons.FirstOrDefault()
                      ?? cand.RejectionReasons.FirstOrDefault()
                      ?? "blocked";
            rec.BlockedCandidate = true;
            if (!warmupReady
                || why.Contains("not healthy", StringComparison.OrdinalIgnoreCase)
                || why.Contains("stale", StringComparison.OrdinalIgnoreCase))
            {
                return Fail(rec, "warmup", FrozenLiveDebugConstants.Reason.InsufficientWarmup, why);
            }
            return Fail(rec, "hard-block", FrozenLiveDebugConstants.Reason.HardBlocked, why);
        }

        // MES disagreement — only when confirmation is present and disagrees (not missing).
        if (ctx.ConfirmationAgreement == ConfirmationAgreement.Disagrees)
        {
            rec.BlockedCandidate = true;
            return Fail(rec, "confirmation", FrozenLiveDebugConstants.Reason.MesConfirmationDisagrees,
                "MES confirmation disagrees");
        }

        if (cand.Status is OpportunityStatus.Rejected)
        {
            rec.BlockedCandidate = true;
            var why = cand.RejectionReasons.FirstOrDefault() ?? "rejected";
            // Prefer explicit MES missing over generic confirmation failed when agreement unavailable.
            if (ctx.ConfirmationAgreement == ConfirmationAgreement.Unavailable
                && why.Contains("confirm", StringComparison.OrdinalIgnoreCase))
                return Fail(rec, "confirmation", FrozenLiveDebugConstants.Reason.MesConfirmationMissing, why);
            return Fail(rec, "detector", ClassifyRejection(why, ctx.ConfirmationAgreement), why);
        }

        if (cand.Status is not OpportunityStatus.ReadyCandidate)
        {
            rec.BlockedCandidate = true;
            return Fail(rec, "detector", FrozenLiveDebugConstants.Reason.NotReadyCandidate,
                $"status={cand.Status}; missing={string.Join(';', cand.MissingConditions.Take(3))}");
        }

        rec.ReadyCandidate = true;
        // Legacy alias: only ReadyCandidate counts as a "raw trading candidate".
        rec.CandidateGenerated = true;

        rec.Eligible = cand.Eligibility?.IsTradeableRankEligible == true;
        if (!rec.Eligible)
        {
            var why = cand.Eligibility?.Reasons.FirstOrDefault()
                      ?? cand.PrimaryMissingReason
                      ?? "not tradeable-rank eligible";
            return Fail(rec, "eligibility", ClassifyRejection(why, ctx.ConfirmationAgreement), why);
        }

        var matches = FrozenScalperPromotion.MatchesFrozenBinding(cand);
        var promotable = FrozenScalperPromotion.IsLivePromotable(
            cand, TradingMode.OpportunityEngine, isHistoricalResearch: false);
        var isBest = snap.Best is not null
                     && string.Equals(snap.Best.Id, cand.Id, StringComparison.OrdinalIgnoreCase)
                     && snap.Best.Direction == cand.Direction;

        if (!matches || !promotable)
            return Fail(rec, "promotion", FrozenLiveDebugConstants.Reason.PromotionBlocked,
                matches ? "IsLivePromotable=false" : $"frozen binding failed (hash={cand.ConfigurationHash})");

        if (!isBest)
        {
            rec.Promoted = false;
            return Fail(rec, "ranking", FrozenLiveDebugConstants.Reason.NotBestRanked,
                $"best={snap.Best?.Id}:{snap.Best?.Direction} this={cand.Id}:{dir}");
        }

        rec.Promoted = true;
        rec.CandidateRank = 1;
        var homeReady = string.Equals(snap.Decision?.HomeStatus, "CANDIDATE READY", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(snap.PrimaryStatusLabel, "CANDIDATE READY", StringComparison.OrdinalIgnoreCase);
        rec.TradeReadyPublished = homeReady;
        rec.Persisted = true;
        rec.UiRendered = homeReady;

        if (!homeReady)
            return Fail(rec, "publication", FrozenLiveDebugConstants.Reason.PublicationFailed,
                $"homeStatus={snap.Decision?.HomeStatus ?? snap.PrimaryStatusLabel}");

        rec.RejectionStage = "none";
        rec.RejectionCode = FrozenLiveDebugConstants.Reason.Ok;
        rec.RejectionExplanation = "frozen VwapReclaim ReadyCandidate promoted and published";
        return rec;
    }

    private static FrozenEvaluationRecord Fail(
        FrozenEvaluationRecord rec, string stage, string code, string explanation)
    {
        rec.RejectionStage = stage;
        rec.RejectionCode = code;
        rec.RejectionExplanation = explanation;
        return rec;
    }

    public static string ClassifyRejection(string why, ConfirmationAgreement agreement = ConfirmationAgreement.Unavailable)
    {
        var w = why.ToLowerInvariant();
        if (w.Contains("disagree") || agreement == ConfirmationAgreement.Disagrees)
            return FrozenLiveDebugConstants.Reason.MesConfirmationDisagrees;
        if ((w.Contains("confirm") || w.Contains("mes")) && agreement == ConfirmationAgreement.Unavailable)
            return FrozenLiveDebugConstants.Reason.MesConfirmationMissing;
        if (w.Contains("reward") || w.Contains("r:r") || w.Contains("rr ") || w.Contains("min reward"))
            return FrozenLiveDebugConstants.Reason.RewardRiskTooLow;
        if (w.Contains("risk") || w.Contains("stop distance") || w.Contains("max risk"))
            return FrozenLiveDebugConstants.Reason.RiskTooLarge;
        if (w.Contains("geometry") || w.Contains("invalid stop") || w.Contains("structure width"))
            return FrozenLiveDebugConstants.Reason.InvalidGeometry;
        if (w.Contains("crossing") || w.Contains("reclaim") || w.Contains("vwap"))
            return FrozenLiveDebugConstants.Reason.VwapReclaimNotPresent;
        if (w.Contains("expir"))
            return FrozenLiveDebugConstants.Reason.CandidateExpired;
        if (w.Contains("invalid"))
            return FrozenLiveDebugConstants.Reason.CandidateInvalidated;
        if (w.Contains("confirm"))
            return FrozenLiveDebugConstants.Reason.ConfirmationFailed;
        return FrozenLiveDebugConstants.Reason.NotReadyCandidate;
    }
}

using EdgeGuard.Opportunity.FrozenLiveDebug;

namespace EdgeGuard.Opportunity.FrozenScalperOnly;

/// <summary>
/// Post-evaluation allow-list for Frozen Scalper Only.
/// Does not alter detector thresholds or the sealed engine config.
/// </summary>
public static class FrozenScalperOnlyPipeline
{
    public sealed class Result
    {
        public required OpportunityEngineSnapshot Snapshot { get; init; }
        public OpportunityCandidate? Selected { get; init; }
        public bool ExactFrozenHashMatch { get; init; }
        public bool Eligible { get; init; }
        public bool Promoted { get; init; }
        public bool Published { get; init; }
        public string? RejectionStage { get; init; }
        public string? RejectionCode { get; init; }
        public string? RejectionExplanation { get; init; }
        public bool SelectiveGateInvoked { get; init; }
        public IReadOnlyList<OpportunityCandidate> VwapLongShort { get; init; } = [];
    }

    public static Result Select(
        OpportunityEngineSnapshot snap,
        OpportunityEvaluationContext ctx,
        FrozenScalperRuntimeOptions options,
        FrozenScalperOnePositionState? positionState = null)
    {
        const bool selectiveGateInvoked = false;

        if (!options.FrozenScalperOnly)
        {
            return new Result
            {
                Snapshot = snap,
                Selected = snap.Best,
                ExactFrozenHashMatch = snap.Best is not null && FrozenScalperPromotion.MatchesFrozenBinding(snap.Best),
                Eligible = snap.Best?.Eligibility?.IsTradeableRankEligible == true,
                Promoted = snap.Best is not null,
                Published = snap.Best is not null,
                SelectiveGateInvoked = selectiveGateInvoked,
                VwapLongShort = []
            };
        }

        var engineHash = ctx.Config.ComputeConfigurationHash();
        if (!string.Equals(engineHash, FrozenLiveDebugConstants.FrozenConfigHash, StringComparison.OrdinalIgnoreCase))
        {
            return Fail(snap, "config",
                FrozenLiveDebugConstants.Reason.ConfigHashMismatch,
                $"engine hash {engineHash} != frozen {FrozenLiveDebugConstants.FrozenConfigHash}",
                []);
        }

        if (!string.Equals(options.FrozenProfileHash, FrozenLiveDebugConstants.FrozenProfileHash, StringComparison.OrdinalIgnoreCase))
        {
            return Fail(snap, "profile",
                "WRONG_PROFILE_HASH",
                $"profile hash {options.FrozenProfileHash} != frozen {FrozenLiveDebugConstants.FrozenProfileHash}",
                []);
        }

        // Data integrity: do not publish TRADE when MNQ completed cursor lags market
        // (would misalign MES confirmation timestamps). Not a strategy-threshold bypass.
        if (ctx.LatestCompleted1mEndUtc is { } mnqEnd && ctx.EffectiveMarketTimeUtc is { } market)
        {
            var lagSec = (market - mnqEnd).TotalSeconds;
            if (lagSec > FrozenLiveDebugConstants.MnqCompletedLagStaleSeconds)
            {
                return Fail(snap, "mnq-coverage",
                    FrozenLiveDebugConstants.Reason.MnqCompletedBarLagging,
                    $"MNQ LatestCompleted lags effective market by {lagSec:0}s (data issue)",
                    []);
            }
        }

        // Publication safety only: the sealed detector still evaluates unchanged, but live
        // publication refuses missing, flat, or internally inconsistent completed-bar OHLC.
        if (ctx.LatestCompleted1mHigh is not { } high
            || ctx.LatestCompleted1mLow is not { } low
            || ctx.LatestCompleted1mClose is not { } close
            || high <= low
            || close < low
            || close > high)
        {
            return Fail(snap, "data",
                FrozenLiveDebugConstants.Reason.InvalidCompletedBarOhlc,
                "completed MNQ/NQ 1m OHLC is missing, flat, or invalid",
                []);
        }

        var vwap = snap.All
            .Where(c => c.PatternId == OpportunityPatternId.VwapReclaim)
            .Where(c => c.Direction is OpportunityDirection.Long or OpportunityDirection.Short)
            .ToList();

        OpportunityCandidate? pick = null;
        string? stage = null, code = null, explanation = null;
        bool exactMatch = false, eligible = false, promoted = false, published = false;

        // Prefer engine Best when already frozen-promotable, else scan Long then Short.
        var ordered = new List<OpportunityCandidate>();
        if (snap.Best is { PatternId: OpportunityPatternId.VwapReclaim } best
            && best.Direction is OpportunityDirection.Long or OpportunityDirection.Short)
            ordered.Add(best);
        foreach (var dir in new[] { OpportunityDirection.Long, OpportunityDirection.Short })
        {
            var c = vwap.FirstOrDefault(x => x.Direction == dir);
            if (c is not null && ordered.All(o => o.Id != c.Id))
                ordered.Add(c);
        }

        foreach (var cand in ordered)
        {
            var match = FrozenScalperPromotion.MatchesFrozenBinding(cand);
            if (!match)
            {
                stage ??= "identity";
                code ??= "WRONG_CONFIG_HASH";
                explanation ??= $"candidate hash {cand.ConfigurationHash} != frozen";
                continue;
            }

            exactMatch = true;

            if (positionState is not null
                && positionState.WouldOverlap(ctx.Instrument, ctx.LatestCompleted1mEndUtc ?? ctx.NowUtc))
            {
                stage = "position";
                code = FrozenLiveDebugConstants.Reason.PositionAlreadyActive;
                explanation = "one simulated position already open for instrument";
                continue;
            }

            if (!FrozenScalperPromotion.IsLivePromotable(cand, TradingMode.OpportunityEngine, ctx.IsHistoricalResearch))
            {
                if (cand.Status is OpportunityStatus.Blocked or OpportunityStatus.Rejected)
                {
                    stage ??= "detector";
                    code ??= cand.Status == OpportunityStatus.Blocked
                        ? FrozenLiveDebugConstants.Reason.HardBlocked
                        : FrozenEvaluationClassifier.ClassifyRejection(
                            cand.RejectionReasons.FirstOrDefault() ?? "rejected",
                            ctx.ConfirmationAgreement);
                    explanation ??= cand.BlockingReasons.FirstOrDefault()
                                    ?? cand.RejectionReasons.FirstOrDefault()
                                    ?? cand.PrimaryMissingReason
                                    ?? cand.Status.ToString();
                }
                else
                {
                    stage ??= "eligibility";
                    code ??= FrozenLiveDebugConstants.Reason.NotReadyCandidate;
                    explanation ??= cand.Eligibility?.Reasons.FirstOrDefault()
                                    ?? cand.PrimaryMissingReason
                                    ?? $"status={cand.Status}";
                }
                continue;
            }

            eligible = true;
            promoted = true;
            published = true;
            pick = cand;
            stage = "none";
            code = FrozenLiveDebugConstants.Reason.Ok;
            explanation = "frozen VwapReclaim ReadyCandidate promoted";
            break;
        }

        if (pick is null && stage is null)
        {
            stage = "detector";
            code = FrozenLiveDebugConstants.Reason.VwapReclaimNotPresent;
            explanation = "no VwapReclaim Long/Short candidate";
        }

        var decision = LiveDecisionComposer.Compose(ctx, pick, pick ?? vwap.FirstOrDefault());
        if (pick is not null)
        {
            decision = decision with
            {
                HomeStatus = "CANDIDATE READY",
                LifecycleStage = "Candidate Ready"
            };
        }
        else if (decision.HomeStatus is "CANDIDATE READY")
        {
            decision = decision with { HomeStatus = "NO TRADE", WhyNoTrade = explanation ?? "not frozen-promotable" };
        }

        var rewritten = new OpportunityEngineSnapshot
        {
            EngineVersion = snap.EngineVersion,
            EvaluatedAtUtc = snap.EvaluatedAtUtc,
            All = vwap,
            Best = pick,
            ObservedFocus = pick ?? vwap.FirstOrDefault(),
            ClosestIneligible = pick is null
                ? vwap.FirstOrDefault(c => c.Eligibility?.IsTradeableRankEligible != true)
                : null,
            Decision = decision,
            PrimaryStatusLabel = pick is not null ? "CANDIDATE READY" : "NO TRADE",
            ScoreDisclaimer = snap.ScoreDisclaimer,
            SelectedCandidateId = pick?.Id,
            TradingMode = TradingMode.OpportunityEngine,
            TradingModeLabel = "Frozen VwapReclaim",
            TradingModeConfigHash = FrozenLiveDebugConstants.FrozenConfigHash,
            TradingModeVersion = snap.TradingModeVersion,
            ModeQualifiers =
            [
                "FrozenScalperOnly",
                "SignalBook=OnePosition / BestRanked",
                $"profileHash={FrozenLiveDebugConstants.FrozenProfileHash}"
            ],
            ModeBlockers = pick is null && code is not null && code != FrozenLiveDebugConstants.Reason.Ok
                ? [explanation ?? code]
                : [],
            Diagnostics =
            [
                "FrozenScalperOnly=true",
                $"frozenProfileHash={FrozenLiveDebugConstants.FrozenProfileHash}",
                $"frozenConfigHash={FrozenLiveDebugConstants.FrozenConfigHash}",
                $"engineHash={engineHash}",
                $"vwapCandidates={vwap.Count}",
                $"selected={pick?.Id ?? "none"}",
                $"rejection={code ?? "none"}"
            ]
        };

        return new Result
        {
            Snapshot = rewritten,
            Selected = pick,
            ExactFrozenHashMatch = exactMatch || pick is not null,
            Eligible = eligible,
            Promoted = promoted,
            Published = published,
            RejectionStage = stage,
            RejectionCode = code,
            RejectionExplanation = explanation,
            SelectiveGateInvoked = selectiveGateInvoked,
            VwapLongShort = vwap
        };
    }

    private static Result Fail(
        OpportunityEngineSnapshot snap,
        string stage,
        string code,
        string explanation,
        IReadOnlyList<OpportunityCandidate> vwap)
    {
        var decision = (snap.Decision ?? new LiveDecisionPack()) with
        {
            HomeStatus = "NO TRADE",
            WhyNoTrade = explanation
        };
        return new Result
        {
            Snapshot = new OpportunityEngineSnapshot
            {
                EngineVersion = snap.EngineVersion,
                EvaluatedAtUtc = snap.EvaluatedAtUtc,
                All = vwap.Count > 0 ? vwap.ToList() : snap.All.Where(c => c.PatternId == OpportunityPatternId.VwapReclaim).ToList(),
                Best = null,
                ObservedFocus = null,
                ClosestIneligible = null,
                Decision = decision,
                PrimaryStatusLabel = "NO TRADE",
                ScoreDisclaimer = snap.ScoreDisclaimer,
                TradingMode = TradingMode.OpportunityEngine,
                TradingModeLabel = "Frozen VwapReclaim",
                TradingModeConfigHash = FrozenLiveDebugConstants.FrozenConfigHash,
                TradingModeVersion = snap.TradingModeVersion,
                ModeQualifiers = ["FrozenScalperOnly", "SignalBook=OnePosition / BestRanked"],
                ModeBlockers = [explanation],
                Diagnostics = [$"rejection={code}", explanation]
            },
            Selected = null,
            ExactFrozenHashMatch = false,
            Eligible = false,
            Promoted = false,
            Published = false,
            RejectionStage = stage,
            RejectionCode = code,
            RejectionExplanation = explanation,
            SelectiveGateInvoked = false,
            VwapLongShort = vwap
        };
    }
}

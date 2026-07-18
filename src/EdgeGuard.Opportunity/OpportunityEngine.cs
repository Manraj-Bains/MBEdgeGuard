using EdgeGuard.Opportunity.Research;

namespace EdgeGuard.Opportunity;

public sealed class OpportunityEngine
{
    private readonly OpportunityEngineConfig _config;
    private string? _previousBestId;
    private OpportunityStatus? _previousBestStatus;
    private int? _previousBestScore;
    private readonly Dictionary<string, OpportunityStatus> _lastStatus = new(StringComparer.Ordinal);
    private readonly CandidateEventRecorder _recorder;
    private readonly OpportunityOutcomeTracker _outcomes;
    private readonly ResearchStore? _researchStore;
    private readonly LearningEngine? _learning;

    public OpportunityEngine(
        OpportunityEngineConfig? config = null,
        CandidateEventRecorder? recorder = null,
        OpportunityOutcomeTracker? outcomes = null,
        ResearchStore? researchStore = null,
        LearningEngine? learning = null)
    {
        _config = config ?? OpportunityEngineConfig.CreateDefaults();
        _recorder = recorder ?? new CandidateEventRecorder();
        _outcomes = outcomes ?? new OpportunityOutcomeTracker(_config.SameBarAmbiguity);
        _researchStore = researchStore;
        _learning = learning;
    }

    public OpportunityEngineConfig Config => _config;
    public CandidateEventRecorder Recorder => _recorder;
    public OpportunityOutcomeTracker Outcomes => _outcomes;
    public ResearchStore? ResearchStore => _researchStore;
    public LearningEngine? Learning => _learning;

    public OpportunityEngineSnapshot Evaluate(OpportunityEvaluationContext ctx)
    {
        var evaluation = ctx;
        if (!ReferenceEquals(ctx.Config, _config))
        {
            evaluation = CloneContext(ctx, _config);
        }

        var all = PatternEvaluators.EvaluateAll(evaluation).ToList();
        ApplyExpiry(all, evaluation);
        foreach (var c in all)
        {
            c.Eligibility = OpportunityEligibility.EvaluateRankEligibility(c, evaluation);
            c.SetupProgressLabel = c.Eligibility?.SetupProgressLabel ?? c.SetupProgressLabel;
            if (c.Levels.TriggerPrice is not null && evaluation.Last is not null)
                c.DistanceFromPricePoints = Math.Abs(c.Levels.TriggerPrice.Value - evaluation.Last.Value);
        }

        var modeCfg = evaluation.ModeConfig
                      ?? SelectiveScalperConfigStore.BuildOpportunityEngineMode(evaluation.Config);
        var modeState = evaluation.ModeState ?? new TradingModeState
        {
            ActiveMode = evaluation.TradingMode,
            ActiveConfigHash = modeCfg.Research.StrategyConfigHash
        };

        // Live-only Selective Scalper gates — never in historical research or FrozenScalperOnly.
        if (!evaluation.IsHistoricalResearch
            && !evaluation.FrozenScalperOnly
            && modeCfg.Mode == TradingMode.SelectiveScalper)
            SelectiveScalperGate.ApplyPromotionFilter(all, evaluation, modeCfg, modeState);

        // Never mutate the sealed engine config in FrozenScalperOnly — HysteresisScoreMargin
        // participates in ComputeConfigurationHash (must stay 8642781541a42b02).
        var rankConfig = modeCfg.Engine;
        if (!evaluation.FrozenScalperOnly)
            rankConfig.HysteresisScoreMargin = modeCfg.Ranking.HysteresisScoreMargin;

        OpportunityCandidate? todaysBest;
        if (evaluation.FrozenScalperOnly)
        {
            // Exact frozen allow-list: VwapReclaim + frozen hash via FrozenScalperPromotion only.
            // No ResearchSupported requirement, no selective pattern filter.
            todaysBest = all
                .Where(c => FrozenScalperPromotion.IsLivePromotable(
                    c, TradingMode.OpportunityEngine, evaluation.IsHistoricalResearch))
                .OrderBy(c => c.Direction == OpportunityDirection.Long ? 0 : 1)
                .ThenByDescending(c => c.Score.Total)
                .FirstOrDefault();
        }
        else
        {
            todaysBest = OpportunityRanker.SelectTodaysBest(
                all,
                rankConfig,
                _previousBestId,
                _previousBestScore,
                _previousBestStatus,
                modeCfg.Mode,
                evaluation.IsHistoricalResearch);
        }
        var observedLeader = OpportunityRanker.SelectBest(all, rankConfig, null, null, null);
        var closest = todaysBest is null
            ? OpportunityRanker.SelectClosestIneligible(all)
            : null;

        var observedFocus = todaysBest ?? observedLeader ?? closest;
        var decision = LiveDecisionComposer.Compose(evaluation, todaysBest, observedFocus);

        var modeQualifiers = new List<string>();
        var modeBlockers = new List<string>();
        string? noScalp = null;
        if (evaluation.FrozenScalperOnly)
        {
            modeQualifiers.Add("FrozenScalperOnly");
        }
        else if (!evaluation.IsHistoricalResearch && modeCfg.Mode == TradingMode.SelectiveScalper)
        {
            if (todaysBest is null)
            {
                noScalp = "NO RESEARCH-SUPPORTED SCALP AVAILABLE";
                decision = decision with
                {
                    HomeStatus = decision.HomeStatus is "NO TRADE" or "INVALIDATED" or "BLOCKED"
                        ? decision.HomeStatus
                        : "NO TRADE",
                    WhyNoTrade = string.IsNullOrWhiteSpace(decision.WhyNoTrade)
                        ? "No research-supported Selective Scalper profile is eligible for promotion right now. Not claimed profitable."
                        : decision.WhyNoTrade
                };
            }

            var focus = observedFocus;
            if (focus is not null)
            {
                var gate = SelectiveScalperGate.Evaluate(focus, evaluation, modeCfg, modeState);
                modeQualifiers.AddRange(gate.Qualifiers);
                modeBlockers.AddRange(gate.Blockers);
            }
        }

        if (todaysBest is not null)
        {
            RecordTransitions(todaysBest, evaluation.Instrument);
            _previousBestId = todaysBest.Id;
            _previousBestStatus = todaysBest.Status;
            _previousBestScore = todaysBest.Score.Total;
            modeState.ActiveCandidateId = todaysBest.Id;
            if (todaysBest.Status == OpportunityStatus.ReadyCandidate && !evaluation.FrozenScalperOnly)
            {
                var day = DateOnly.FromDateTime((evaluation.EffectiveMarketTimeUtc ?? evaluation.NowUtc).UtcDateTime);
                if (modeState.PromotedReadyCountDay != day)
                {
                    modeState.PromotedReadyCountDay = day;
                    modeState.PromotedReadyCountToday = 0;
                }
            }
        }
        else
        {
            if (observedLeader is not null)
                RecordTransitions(observedLeader, evaluation.Instrument);
            _previousBestId = null;
            _previousBestStatus = null;
            _previousBestScore = null;
            modeState.ActiveCandidateId = null;
        }

        if (!evaluation.FrozenScalperOnly)
            RecordResearch(all, evaluation);

        return new OpportunityEngineSnapshot
        {
            Best = todaysBest,
            ObservedFocus = observedFocus,
            ClosestIneligible = closest,
            All = all
                .OrderBy(c => RankingSortKey(c))
                .ThenByDescending(c => c.Score.Total)
                .ToList(),
            PrimaryStatusLabel = modeCfg.Mode == TradingMode.SelectiveScalper && todaysBest is null && noScalp is not null
                ? (decision.HomeStatus == "BLOCKED" || decision.HomeStatus == "INVALIDATED"
                    ? decision.HomeStatus
                    : "NO TRADE")
                : decision.HomeStatus,
            Decision = decision,
            EvaluatedAtUtc = evaluation.NowUtc,
            SelectedCandidateId = todaysBest?.Id,
            TradingMode = modeCfg.Mode,
            TradingModeLabel = TradingModeCatalog.WireLabel(modeCfg.Mode),
            TradingModeConfigHash = modeCfg.Research.StrategyConfigHash,
            TradingModeVersion = modeCfg.ModeVersion,
            ModeQualifiers = modeQualifiers,
            ModeBlockers = modeBlockers,
            NoSupportedScalpMessage = noScalp,
            Diagnostics =
            [
                OpportunitySafetyGates.NewsDisplayLabel(evaluation),
                $"tradingMode={modeCfg.Mode}",
                $"modeHash={modeCfg.Research.StrategyConfigHash}",
                $"configHash={rankConfig.ComputeConfigurationHash()}",
                $"patterns={all.Count}",
                $"tradeablePool={all.Count(c => c.Eligibility?.IsTradeableRankEligible == true)}",
                $"todaysBestEligible={all.Count(c => LiveDecisionComposer.IsResearchPromoted(c.ResearchLabel) && c.Eligibility?.IsTradeableRankEligible == true)}",
                $"regime={decision.RegimeLabel}",
                $"session={decision.SessionLabel}"
            ]
        };
    }

    /// <summary>Clear live candidate selection / hysteresis after a mode switch. Never touches market data.</summary>
    public void ResetLiveSelectionState()
    {
        _previousBestId = null;
        _previousBestStatus = null;
        _previousBestScore = null;
        _lastStatus.Clear();
    }

    /// <summary>
    /// Record a completed hypothetical outcome into the learning store (feeds research; never auto-activates filters).
    /// </summary>
    public void RecordHypotheticalOutcome(
        OpportunityCandidate candidate,
        OpportunityEvaluationContext ctx,
        OpportunityOutcome outcome)
    {
        _learning?.RecordCompleted(candidate, ctx, outcome, decision: null);
    }

    private void RecordResearch(IReadOnlyList<OpportunityCandidate> all, OpportunityEvaluationContext evaluation)
    {
        if (_researchStore is null) return;
        foreach (var c in all)
        {
            if (c.Status is OpportunityStatus.Watching
                or OpportunityStatus.Building
                or OpportunityStatus.TriggerPending
                or OpportunityStatus.ReadyCandidate
                or OpportunityStatus.Rejected
                or OpportunityStatus.Blocked)
            {
                var rec = ResearchLifecycle.FromCandidate(c, evaluation, HypotheticalFillModel.ConfirmationClose);
                _researchStore.UpsertCandidate(rec);
            }
        }
    }

    private static int RankingSortKey(OpportunityCandidate c)
    {
        if (c.Eligibility?.IsTradeableRankEligible == true)
        {
            return c.Status switch
            {
                OpportunityStatus.ReadyCandidate => 0,
                OpportunityStatus.TriggerPending => 1,
                OpportunityStatus.Building => 2,
                OpportunityStatus.Watching => 3,
                _ => 4
            };
        }
        return c.Status switch
        {
            OpportunityStatus.Rejected => 6,
            OpportunityStatus.Blocked => 7,
            _ => 5
        };
    }

    private void ApplyExpiry(List<OpportunityCandidate> all, OpportunityEvaluationContext ctx)
    {
        foreach (var c in all)
        {
            if (c.AgeBars >= _config.SetupExpiryBars
                && c.Status is OpportunityStatus.Building or OpportunityStatus.TriggerPending or OpportunityStatus.ReadyCandidate)
            {
                c.Status = OpportunityStatus.Rejected;
                c.RejectionReasons.Add($"Expired after {_config.SetupExpiryBars} bars.");
            }

            // Structural invalidation when last trades through stop.
            if (c.Levels.StopReference is not null && ctx.Last is not null
                && c.Status is OpportunityStatus.ReadyCandidate or OpportunityStatus.TriggerPending)
            {
                var broken = c.Direction == OpportunityDirection.Long
                    ? ctx.Last < c.Levels.StopReference
                    : ctx.Last > c.Levels.StopReference;
                if (broken)
                {
                    c.Status = OpportunityStatus.Rejected;
                    c.RejectionReasons.Add("Structural level broken (price through stop reference).");
                    c.Eligibility = OpportunityEligibility.EvaluateRankEligibility(c, ctx);
                }
            }
            if (c.AgeBars >= _config.SetupExpiryBars
                && c.RejectionReasons.Any(r => r.StartsWith("Expired", StringComparison.Ordinal)))
            {
                c.Eligibility = OpportunityEligibility.EvaluateRankEligibility(c, ctx);
            }
        }
    }

    private void RecordTransitions(OpportunityCandidate best, string instrument)
    {
        if (_lastStatus.TryGetValue(best.Id, out var prev) && prev == best.Status)
            return;

        _lastStatus[best.Id] = best.Status;
        _recorder.Append(new OpportunityEvent
        {
            CandidateId = best.Id,
            PatternId = best.PatternId,
            Instrument = instrument,
            Direction = best.Direction,
            FromStatus = prev,
            ToStatus = best.Status,
            RuleScore = best.Score.Total,
            Trigger = best.Levels.TriggerPrice,
            EntryLow = best.Levels.EntryZoneLow,
            EntryHigh = best.Levels.EntryZoneHigh,
            Stop = best.Levels.StopReference,
            Target1 = best.Levels.Target1,
            Target2 = best.Levels.Target2,
            RiskPoints = best.Risk.RiskPoints,
            Explanation = best.Explanation,
            AtUtc = best.LastEvaluatedUtc,
            ConfigurationHash = best.ConfigurationHash,
            ResearchLabel = best.ResearchLabel
        });
    }

    private static OpportunityEvaluationContext CloneContext(
        OpportunityEvaluationContext ctx,
        OpportunityEngineConfig config) =>
        new()
        {
            NowUtc = ctx.NowUtc,
            Instrument = ctx.Instrument,
            BridgeConnected = ctx.BridgeConnected,
            PipeStale = ctx.PipeStale,
            GuidanceActivated = ctx.GuidanceActivated,
            ValidationStatus = ctx.ValidationStatus,
            PriorObservationsForPattern = ctx.PriorObservationsForPattern,
            ResearchProfiles = ctx.ResearchProfiles,
            Last = ctx.Last,
            TickSize = ctx.TickSize,
            PointValue = ctx.PointValue,
            SeriesHealth1m = ctx.SeriesHealth1m,
            SeriesHealth5m = ctx.SeriesHealth5m,
            SeriesHealth15m = ctx.SeriesHealth15m,
            SeriesHealthConf1m = ctx.SeriesHealthConf1m,
            ContextReady = ctx.ContextReady,
            Vwap = ctx.Vwap,
            Atr1 = ctx.Atr1,
            Atr5 = ctx.Atr5,
            Atr15 = ctx.Atr15,
            TrendEfficiency15m = ctx.TrendEfficiency15m,
            RelativeVolume = ctx.RelativeVolume,
            VwapCrossings = ctx.VwapCrossings,
            Direction1m = ctx.Direction1m,
            Direction5m = ctx.Direction5m,
            Direction15m = ctx.Direction15m,
            Activity = ctx.Activity,
            Condition = ctx.Condition,
            ConfirmationAgreement = ctx.ConfirmationAgreement,
            RangeHigh5m = ctx.RangeHigh5m,
            RangeLow5m = ctx.RangeLow5m,
            SwingHigh5m = ctx.SwingHigh5m,
            SwingLow5m = ctx.SwingLow5m,
            LatestCompleted1mClose = ctx.LatestCompleted1mClose,
            LatestCompleted1mHigh = ctx.LatestCompleted1mHigh,
            LatestCompleted1mLow = ctx.LatestCompleted1mLow,
            LatestCompleted1mEndUtc = ctx.LatestCompleted1mEndUtc,
            CurrentForming1mEndUtc = ctx.CurrentForming1mEndUtc,
            EffectiveMarketTimeUtc = ctx.EffectiveMarketTimeUtc,
            NewsStatus = ctx.NewsStatus,
            NewsExplanation = ctx.NewsExplanation,
            Config = config,
            TradingMode = ctx.TradingMode,
            ModeConfig = ctx.ModeConfig,
            ModeState = ctx.ModeState,
            IsHistoricalResearch = ctx.IsHistoricalResearch,
            FrozenScalperOnly = ctx.FrozenScalperOnly,
            PreviousBestCandidateId = ctx.PreviousBestCandidateId,
            PreviousBestStatus = ctx.PreviousBestStatus,
            PreviousBestScore = ctx.PreviousBestScore
        };
}

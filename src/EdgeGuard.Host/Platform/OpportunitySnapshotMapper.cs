using EdgeGuard.Analytics;
using EdgeGuard.Opportunity;
using EdgeGuard.Opportunity.Research;
using EdgeGuard.Host.Protocol;

namespace EdgeGuard.Host.Platform;

public static class OpportunitySnapshotMapper
{
    public static OpportunityContextInfo ToWire(OpportunityEngineSnapshot snap, ResearchIntelligenceSummaryInfo? researchSummary = null)
    {
        return new OpportunityContextInfo
        {
            EngineVersion = snap.EngineVersion,
            PrimaryStatusLabel = snap.PrimaryStatusLabel,
            ScoreDisclaimer = snap.ScoreDisclaimer,
            EvaluatedAtUtc = snap.EvaluatedAtUtc,
            SelectedCandidateId = snap.SelectedCandidateId,
            Diagnostics = snap.Diagnostics,
            Best = snap.Best is null ? null : MapCandidate(snap.Best),
            ObservedFocus = snap.ObservedFocus is null ? null : MapCandidate(snap.ObservedFocus),
            ClosestIneligible = snap.ClosestIneligible is null ? null : MapCandidate(snap.ClosestIneligible),
            All = snap.All.Select(MapCandidate).ToList(),
            Decision = snap.Decision is null ? null : MapDecision(snap.Decision),
            ResearchSummary = researchSummary,
            TradingMode = snap.TradingMode.ToString(),
            TradingModeLabel = snap.TradingModeLabel,
            TradingModeConfigHash = snap.TradingModeConfigHash,
            TradingModeVersion = snap.TradingModeVersion,
            ModeQualifiers = snap.ModeQualifiers,
            ModeBlockers = snap.ModeBlockers,
            NoSupportedScalpMessage = snap.NoSupportedScalpMessage
        };
    }

    private static LiveDecisionInfo MapDecision(LiveDecisionPack d) => new()
    {
        HomeStatus = d.HomeStatus,
        LifecycleStage = d.LifecycleStage,
        IsTodaysBest = d.IsTodaysBest,
        CurrentMarketPrice = d.CurrentMarketPrice,
        StrengthReasons = d.StrengthReasons,
        Warnings = d.Warnings,
        WaitingMet = d.WaitingMet,
        WaitingMissing = d.WaitingMissing,
        EstimatedCompletion = d.EstimatedCompletion,
        RegimeLabel = d.RegimeLabel,
        RegimeExplanation = d.RegimeExplanation,
        SessionLabel = d.SessionLabel,
        SessionNote = d.SessionNote,
        ResearchFeedback = d.ResearchFeedback,
        ExecutionExplanation = d.ExecutionExplanation,
        ExpectedInvalidation = d.ExpectedInvalidation,
        TimeLimitNote = d.TimeLimitNote,
        AgeSeconds = d.AgeSeconds,
        ExpiresAtUtc = d.ExpiresAtUtc,
        TradePlanDirection = d.TradePlanDirection,
        TradePlanEntry = d.TradePlanEntry,
        TradePlanStop = d.TradePlanStop,
        TradePlanTarget1 = d.TradePlanTarget1,
        TradePlanTarget2 = d.TradePlanTarget2,
        TradePlanRisk = d.TradePlanRisk,
        TradePlanRewardRisk = d.TradePlanRewardRisk,
        WhyNoTrade = d.WhyNoTrade,
        EdgeSuggestions = []
    };

    public static OpportunityCandidateInfo MapCandidate(OpportunityCandidate c) => new()
    {
        Id = c.Id,
        PatternId = c.PatternId.ToString(),
        PatternName = c.PatternName,
        PatternVersion = c.PatternVersion,
        Direction = c.Direction.ToString(),
        Status = c.Status.ToString(),
        Score = new OpportunityScoreInfo
        {
            Total = c.Score.Total,
            MaxTotal = c.Score.MaxTotal,
            DisclaimerText = c.Score.DisclaimerText,
            Lines = c.Score.Lines.Select(l => new OpportunityScoreLineInfo
            {
                Category = l.Category,
                Earned = l.Earned,
                Max = l.Max
            }).ToList()
        },
        Levels = new OpportunityLevelsInfo
        {
            TriggerPrice = c.Levels.TriggerPrice,
            EntryZoneLow = c.Levels.EntryZoneLow,
            EntryZoneHigh = c.Levels.EntryZoneHigh,
            StopReference = c.Levels.StopReference,
            Target1 = c.Levels.Target1,
            Target2 = c.Levels.Target2,
            LevelsStale = c.Levels.LevelsStale
        },
        Risk = new OpportunityRiskInfo
        {
            RiskPoints = c.Risk.RiskPoints,
            RewardPointsT1 = c.Risk.RewardPointsT1,
            RewardPointsT2 = c.Risk.RewardPointsT2,
            RewardToRiskT1 = c.Risk.RewardToRiskT1,
            RewardToRiskT2 = c.Risk.RewardToRiskT2,
            RiskPerMnq = c.Risk.RiskPerMnq,
            RiskPerNq = c.Risk.RiskPerNq,
            SuggestedMnqContracts = c.Risk.SuggestedMnqContracts,
            SuggestedNqContracts = c.Risk.SuggestedNqContracts,
            ContractSizingNote = c.Risk.ContractSizingNote,
            Notes = c.Risk.Notes
        },
        Conditions = c.Conditions.Select(x => new OpportunityConditionInfo
        {
            Id = x.Id,
            Label = x.Label,
            Required = x.Required,
            Met = x.Met,
            Unavailable = x.Unavailable,
            Detail = x.Detail
        }).ToList(),
        CompletedConditions = c.CompletedConditions,
        MissingConditions = c.MissingConditions,
        RejectionReasons = c.RejectionReasons,
        BlockingReasons = c.BlockingReasons,
        Explanation = c.Explanation,
        PrimaryMissingReason = c.PrimaryMissingReason,
        InvalidationCondition = c.InvalidationCondition,
        ResearchLabel = FormatResearchLabel(c.ResearchLabel),
        DataFreshness = c.DataFreshness,
        SetupStartUtc = c.SetupStartUtc,
        LastEvaluatedUtc = c.LastEvaluatedUtc,
        SourceBarUtc = c.SourceBarUtc,
        ConfigurationHash = c.ConfigurationHash,
        Timeline = c.Timeline,
        SetupProgressLabel = c.SetupProgressLabel,
        DistanceFromPricePoints = c.DistanceFromPricePoints,
        TradeableEligible = c.Eligibility?.IsTradeableRankEligible == true,
        Eligibility = c.Eligibility is null ? null : new OpportunityEligibilityInfo
        {
            TradeableEligible = c.Eligibility.IsTradeableRankEligible,
            RequiredConditionsMet = c.Eligibility.RequiredMet,
            RequiredConditionsTotal = c.Eligibility.RequiredTotal,
            SetupProgressLabel = c.Eligibility.SetupProgressLabel,
            BlockingReasons = c.BlockingReasons.ToList(),
            RejectionReasons = c.Eligibility.Reasons.Concat(c.RejectionReasons).Distinct().ToList()
        },
        StrongestRejectionReason = c.RejectionReasons.FirstOrDefault()
            ?? c.Eligibility?.Reasons.FirstOrDefault()
            ?? c.BlockingReasons.FirstOrDefault(),
        SampleStatus = "InsufficientSample"
    };

    private static string FormatResearchLabel(ResearchLabel label) => label switch
    {
        ResearchLabel.Validated or ResearchLabel.ValidatedCandidate => "Validated Candidate",
        ResearchLabel.ResearchSupportedCandidate => "Research-Supported Candidate",
        ResearchLabel.ResearchEligible or ResearchLabel.PreliminaryResearchCandidate => "Preliminary Research Candidate",
        ResearchLabel.ObservedPattern => "Observed Pattern",
        ResearchLabel.ResearchBlocked => "Blocked",
        ResearchLabel.ResearchRejected => "Rejected",
        ResearchLabel.UnvalidatedResearchCandidate or ResearchLabel.UnvalidatedCandidate => "Unvalidated Research Candidate",
        _ => label.ToString()
    };

    public static OpportunityEvaluationContext BuildContext(
        SnapshotMessage snapshot,
        OpportunityEngineConfig config,
        NewsProtectionStatus newsStatus,
        string? newsExplanation,
        bool dataStale,
        bool guidanceActivated,
        string validationStatus,
        DateTimeOffset nowUtc,
        IReadOnlyList<EdgeGuard.Opportunity.Research.PatternResearchProfile>? researchProfiles = null,
        TradingMode tradingMode = TradingMode.OpportunityEngine,
        TradingModeConfig? modeConfig = null,
        TradingModeState? modeState = null,
        bool frozenScalperOnly = false)
    {
        var ctx = snapshot.Context ?? new MarketContextInfo();
        var series = ctx.Series ?? [];
        var m1 = series.FirstOrDefault(s => string.Equals(s.SeriesKey, "primary1m", StringComparison.OrdinalIgnoreCase));

        return new OpportunityEvaluationContext
        {
            NowUtc = nowUtc,
            Instrument = snapshot.Market.Instrument,
            BridgeConnected = true,
            PipeStale = dataStale,
            GuidanceActivated = guidanceActivated,
            ValidationStatus = validationStatus,
            ResearchProfiles = researchProfiles,
            Last = snapshot.Market.Last,
            TickSize = snapshot.Market.TickSize ?? FuturesPointValues.TickSizePoints,
            PointValue = ctx.PointValue,
            SeriesHealth1m = ctx.SeriesHealth?.M1,
            SeriesHealth5m = ctx.SeriesHealth?.M5,
            SeriesHealth15m = ctx.SeriesHealth?.M15,
            SeriesHealthConf1m = ctx.SeriesHealth?.ConfM1,
            ContextReady = ctx.ContextReady == true,
            Vwap = ctx.Vwap,
            Atr1 = ctx.Atr1,
            Atr5 = ctx.Atr5,
            Atr15 = ctx.Atr15,
            TrendEfficiency15m = ctx.TrendEfficiency,
            RelativeVolume = ctx.RelativeVolume,
            VwapCrossings = ctx.VwapCrossings,
            Direction1m = MapDirection(snapshot.Market.Direction),
            Direction5m = MapDirection(snapshot.Market.Direction),
            Direction15m = MapDirection(snapshot.Market.Direction),
            Activity = MapActivity(snapshot.Market.Activity),
            Condition = MapCondition(snapshot.Market.Condition),
            ConfirmationAgreement = MapAgreement(ctx.ConfirmationAgreement),
            RangeHigh5m = ctx.RangeHigh5m,
            RangeLow5m = ctx.RangeLow5m,
            SwingHigh5m = ctx.SwingHigh5m,
            SwingLow5m = ctx.SwingLow5m,
            // Prefer top-level OHLC; fall back to primary1m series diagnostics when Stale/partial
            // frames omit top-level Close but still carry completed-bar OHLC on the series row.
            LatestCompleted1mClose = ctx.LatestCompleted1mClose ?? m1?.LatestCompletedClose,
            LatestCompleted1mHigh = ctx.LatestCompleted1mHigh ?? m1?.LatestCompletedHigh,
            LatestCompleted1mLow = ctx.LatestCompleted1mLow ?? m1?.LatestCompletedLow,
            LatestCompleted1mEndUtc = ctx.LatestCompleted1mEndUtc ?? m1?.LatestCompletedBarUtc,
            CurrentForming1mEndUtc = m1?.CurrentFormingEndUtc,
            EffectiveMarketTimeUtc = ctx.EffectiveMarketTimeUtc ?? snapshot.Market.MarketDataTimeUtc,
            NewsStatus = newsStatus,
            NewsExplanation = newsExplanation,
            Config = config,
            TradingMode = tradingMode,
            ModeConfig = modeConfig,
            ModeState = modeState,
            FrozenScalperOnly = frozenScalperOnly
        };
    }

    private static MarketDirectionObservation MapDirection(string? wire) =>
        wire?.ToLowerInvariant() switch
        {
            "up" => MarketDirectionObservation.Upward,
            "down" => MarketDirectionObservation.Downward,
            "unclear" => MarketDirectionObservation.Unclear,
            _ => MarketDirectionObservation.Unavailable
        };

    private static MarketActivityObservation MapActivity(string? wire) =>
        wire?.ToLowerInvariant() switch
        {
            "quiet" => MarketActivityObservation.Quiet,
            "very_active" => MarketActivityObservation.VeryActive,
            "normal" => MarketActivityObservation.Normal,
            _ => MarketActivityObservation.Unavailable
        };

    private static MarketConditionObservation MapCondition(string? wire) =>
        wire?.ToLowerInvariant() switch
        {
            "trending" => MarketConditionObservation.Trending,
            "ranging" => MarketConditionObservation.Ranging,
            _ => MarketConditionObservation.Unavailable
        };

    private static ConfirmationAgreement MapAgreement(string? wire) =>
        wire?.ToLowerInvariant() switch
        {
            "agrees" => ConfirmationAgreement.Agrees,
            "disagrees" => ConfirmationAgreement.Disagrees,
            "mixed" => ConfirmationAgreement.Mixed,
            _ => ConfirmationAgreement.Unavailable
        };
}

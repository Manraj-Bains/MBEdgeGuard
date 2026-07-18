using System.Text.Json.Serialization;

namespace EdgeGuard.Host.Protocol;

public sealed class SnapshotMessage
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; }

    [JsonPropertyName("type")]
    public string Type { get; set; } = "snapshot";

    [JsonPropertyName("source")]
    public string Source { get; set; } = "mock";

    [JsonPropertyName("sequence")]
    public long Sequence { get; set; }

    [JsonPropertyName("sentAtUtc")]
    public DateTimeOffset SentAtUtc { get; set; }

    [JsonPropertyName("connection")]
    public ConnectionInfo Connection { get; set; } = new();

    [JsonPropertyName("market")]
    public MarketInfo Market { get; set; } = new();

    [JsonPropertyName("decision")]
    public DecisionInfo Decision { get; set; } = new();

    [JsonPropertyName("risk")]
    public RiskInfo Risk { get; set; } = new();

    [JsonPropertyName("context")]
    public MarketContextInfo? Context { get; set; }

    [JsonPropertyName("bridge")]
    public BridgeInfo? Bridge { get; set; }
}

public sealed class HeartbeatMessage
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; }

    [JsonPropertyName("type")]
    public string Type { get; set; } = "heartbeat";

    [JsonPropertyName("source")]
    public string Source { get; set; } = "mock";

    [JsonPropertyName("sequence")]
    public long Sequence { get; set; }

    [JsonPropertyName("sentAtUtc")]
    public DateTimeOffset SentAtUtc { get; set; }
}

public sealed class StatusMessage
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; }

    [JsonPropertyName("type")]
    public string Type { get; set; } = "status";

    [JsonPropertyName("source")]
    public string Source { get; set; } = "mock";

    [JsonPropertyName("sequence")]
    public long Sequence { get; set; }

    [JsonPropertyName("sentAtUtc")]
    public DateTimeOffset SentAtUtc { get; set; }

    [JsonPropertyName("level")]
    public string Level { get; set; } = "info";

    [JsonPropertyName("code")]
    public string Code { get; set; } = string.Empty;

    [JsonPropertyName("message")]
    public string Message { get; set; } = string.Empty;
}

public sealed class ConnectionInfo
{
    [JsonPropertyName("state")]
    public string State { get; set; } = "live";

    [JsonPropertyName("provider")]
    public string Provider { get; set; } = string.Empty;
}

public sealed class MarketInfo
{
    [JsonPropertyName("instrument")]
    public string Instrument { get; set; } = string.Empty;

    [JsonPropertyName("tickSize")]
    public decimal? TickSize { get; set; }

    [JsonPropertyName("last")]
    public decimal? Last { get; set; }

    [JsonPropertyName("bid")]
    public decimal? Bid { get; set; }

    [JsonPropertyName("ask")]
    public decimal? Ask { get; set; }

    [JsonPropertyName("bidSize")]
    public decimal? BidSize { get; set; }

    [JsonPropertyName("askSize")]
    public decimal? AskSize { get; set; }

    [JsonPropertyName("lastTradeVolume")]
    public long? LastTradeVolume { get; set; }

    [JsonPropertyName("sessionVolume")]
    public long? SessionVolume { get; set; }

    [JsonPropertyName("marketDataTimeUtc")]
    public DateTimeOffset? MarketDataTimeUtc { get; set; }

    [JsonPropertyName("direction")]
    public string Direction { get; set; } = "unclear";

    [JsonPropertyName("activity")]
    public string Activity { get; set; } = "normal";

    [JsonPropertyName("speed")]
    public string Speed { get; set; } = "normal";

    [JsonPropertyName("condition")]
    public string Condition { get; set; } = "ranging";
}

public sealed class SeriesHealthInfo
{
    [JsonPropertyName("m1")]
    public string? M1 { get; set; }

    [JsonPropertyName("m5")]
    public string? M5 { get; set; }

    [JsonPropertyName("m15")]
    public string? M15 { get; set; }

    [JsonPropertyName("confM1")]
    public string? ConfM1 { get; set; }

    [JsonPropertyName("confM5")]
    public string? ConfM5 { get; set; }
}

public sealed class MarketContextInfo
{
    [JsonPropertyName("analyticsVersion")]
    public string? AnalyticsVersion { get; set; }

    [JsonPropertyName("strategyVersion")]
    public string? StrategyVersion { get; set; }

    [JsonPropertyName("seriesHealth")]
    public SeriesHealthInfo? SeriesHealth { get; set; }

    [JsonPropertyName("vwap")]
    public decimal? Vwap { get; set; }

    [JsonPropertyName("atr1")]
    public decimal? Atr1 { get; set; }

    [JsonPropertyName("atr5")]
    public decimal? Atr5 { get; set; }

    [JsonPropertyName("atr15")]
    public decimal? Atr15 { get; set; }

    [JsonPropertyName("trendEfficiency")]
    public decimal? TrendEfficiency { get; set; }

    [JsonPropertyName("relativeVolume")]
    public decimal? RelativeVolume { get; set; }

    [JsonPropertyName("vwapCrossings")]
    public int? VwapCrossings { get; set; }

    [JsonPropertyName("newsStatus")]
    public string? NewsStatus { get; set; }

    [JsonPropertyName("newsExplanation")]
    public string? NewsExplanation { get; set; }

    [JsonPropertyName("candidateObserved")]
    public bool? CandidateObserved { get; set; }

    [JsonPropertyName("validationStatus")]
    public string? ValidationStatus { get; set; }

    [JsonPropertyName("guidanceActivated")]
    public bool? GuidanceActivated { get; set; }

    [JsonPropertyName("confirmationInstrument")]
    public string? ConfirmationInstrument { get; set; }

    [JsonPropertyName("confirmationAgreement")]
    public string? ConfirmationAgreement { get; set; }

    [JsonPropertyName("confirmationUnavailableReason")]
    public string? ConfirmationUnavailableReason { get; set; }

    [JsonPropertyName("contextReady")]
    public bool? ContextReady { get; set; }

    [JsonPropertyName("contextReadyReason")]
    public string? ContextReadyReason { get; set; }

    [JsonPropertyName("barsTimestampConvention")]
    public string? BarsTimestampConvention { get; set; }

    [JsonPropertyName("effectiveMarketTimeUtc")]
    public DateTimeOffset? EffectiveMarketTimeUtc { get; set; }

    [JsonPropertyName("analyticsCalculatedAtUtc")]
    public DateTimeOffset? AnalyticsCalculatedAtUtc { get; set; }

    [JsonPropertyName("vwapUnavailableReason")]
    public string? VwapUnavailableReason { get; set; }

    [JsonPropertyName("atr1UnavailableReason")]
    public string? Atr1UnavailableReason { get; set; }

    [JsonPropertyName("atr5UnavailableReason")]
    public string? Atr5UnavailableReason { get; set; }

    [JsonPropertyName("atr15UnavailableReason")]
    public string? Atr15UnavailableReason { get; set; }

    [JsonPropertyName("trendEfficiencyUnavailableReason")]
    public string? TrendEfficiencyUnavailableReason { get; set; }

    [JsonPropertyName("relativeVolumeUnavailableReason")]
    public string? RelativeVolumeUnavailableReason { get; set; }

    [JsonPropertyName("vwapCrossingsUnavailableReason")]
    public string? VwapCrossingsUnavailableReason { get; set; }

    [JsonPropertyName("diagnosticsErrors")]
    public List<string>? DiagnosticsErrors { get; set; }

    [JsonPropertyName("series")]
    public List<SeriesDiagnosticsInfo>? Series { get; set; }

    [JsonPropertyName("liveDecisionState")]
    public string? LiveDecisionState { get; set; }

    [JsonPropertyName("technicalEvidence")]
    public List<string>? TechnicalEvidence { get; set; }

    [JsonPropertyName("stopDistancePoints")]
    public decimal? StopDistancePoints { get; set; }

    [JsonPropertyName("pointValue")]
    public decimal? PointValue { get; set; }

    [JsonPropertyName("rangeHigh5m")]
    public decimal? RangeHigh5m { get; set; }

    [JsonPropertyName("rangeLow5m")]
    public decimal? RangeLow5m { get; set; }

    [JsonPropertyName("swingHigh5m")]
    public decimal? SwingHigh5m { get; set; }

    [JsonPropertyName("swingLow5m")]
    public decimal? SwingLow5m { get; set; }

    [JsonPropertyName("latestCompleted1mClose")]
    public decimal? LatestCompleted1mClose { get; set; }

    [JsonPropertyName("latestCompleted1mHigh")]
    public decimal? LatestCompleted1mHigh { get; set; }

    [JsonPropertyName("latestCompleted1mLow")]
    public decimal? LatestCompleted1mLow { get; set; }

    [JsonPropertyName("latestCompleted1mEndUtc")]
    public DateTimeOffset? LatestCompleted1mEndUtc { get; set; }

    [JsonPropertyName("latestCompletedConfirmation1mOpen")]
    public decimal? LatestCompletedConfirmation1mOpen { get; set; }

    [JsonPropertyName("latestCompletedConfirmation1mHigh")]
    public decimal? LatestCompletedConfirmation1mHigh { get; set; }

    [JsonPropertyName("latestCompletedConfirmation1mLow")]
    public decimal? LatestCompletedConfirmation1mLow { get; set; }

    [JsonPropertyName("latestCompletedConfirmation1mClose")]
    public decimal? LatestCompletedConfirmation1mClose { get; set; }

    [JsonPropertyName("latestCompletedConfirmation1mEndUtc")]
    public DateTimeOffset? LatestCompletedConfirmation1mEndUtc { get; set; }

    [JsonPropertyName("opportunity")]
    public OpportunityContextInfo? Opportunity { get; set; }

    [JsonPropertyName("autonomousExecution")]
    public AutonomousExecutionInfo? AutonomousExecution { get; set; }

    [JsonIgnore]
    public string? SeriesHealthPrimary1m => SeriesHealth?.M1;

    [JsonIgnore]
    public string? SeriesHealthPrimary5m => SeriesHealth?.M5;

    [JsonIgnore]
    public string? SeriesHealthPrimary15m => SeriesHealth?.M15;
}

public sealed class OpportunityContextInfo
{
    [JsonPropertyName("engineVersion")]
    public string? EngineVersion { get; set; }

    [JsonPropertyName("primaryStatusLabel")]
    public string? PrimaryStatusLabel { get; set; }

    [JsonPropertyName("scoreDisclaimer")]
    public string? ScoreDisclaimer { get; set; }

    [JsonPropertyName("evaluatedAtUtc")]
    public DateTimeOffset? EvaluatedAtUtc { get; set; }

    [JsonPropertyName("selectedCandidateId")]
    public string? SelectedCandidateId { get; set; }

    [JsonPropertyName("diagnostics")]
    public List<string>? Diagnostics { get; set; }

    [JsonPropertyName("best")]
    public OpportunityCandidateInfo? Best { get; set; }

    [JsonPropertyName("all")]
    public List<OpportunityCandidateInfo>? All { get; set; }

    [JsonPropertyName("closestIneligible")]
    public OpportunityCandidateInfo? ClosestIneligible { get; set; }

    [JsonPropertyName("observedFocus")]
    public OpportunityCandidateInfo? ObservedFocus { get; set; }

    [JsonPropertyName("decision")]
    public LiveDecisionInfo? Decision { get; set; }

    [JsonPropertyName("researchSummary")]
    public ResearchIntelligenceSummaryInfo? ResearchSummary { get; set; }

    [JsonPropertyName("tradingMode")]
    public string? TradingMode { get; set; }

    [JsonPropertyName("tradingModeLabel")]
    public string? TradingModeLabel { get; set; }

    [JsonPropertyName("tradingModeConfigHash")]
    public string? TradingModeConfigHash { get; set; }

    [JsonPropertyName("tradingModeVersion")]
    public string? TradingModeVersion { get; set; }

    [JsonPropertyName("modeQualifiers")]
    public List<string>? ModeQualifiers { get; set; }

    [JsonPropertyName("modeBlockers")]
    public List<string>? ModeBlockers { get; set; }

    [JsonPropertyName("noSupportedScalpMessage")]
    public string? NoSupportedScalpMessage { get; set; }

    [JsonPropertyName("strategyName")]
    public string? StrategyName { get; set; }

    [JsonPropertyName("signalBook")]
    public string? SignalBook { get; set; }

    [JsonPropertyName("activeSimulatedPositions")]
    public int? ActiveSimulatedPositions { get; set; }

    [JsonPropertyName("currentPositionState")]
    public string? CurrentPositionState { get; set; }

    [JsonPropertyName("publishedSignalsToday")]
    public int? PublishedSignalsToday { get; set; }

    [JsonPropertyName("dataFreshness")]
    public string? DataFreshness { get; set; }

    [JsonPropertyName("sealedTradeCount")]
    public int? SealedTradeCount { get; set; }

    [JsonPropertyName("sealedNqNet")]
    public decimal? SealedNqNet { get; set; }

    [JsonPropertyName("sealedMnqNet")]
    public decimal? SealedMnqNet { get; set; }

    [JsonPropertyName("sealedDateRange")]
    public string? SealedDateRange { get; set; }
}

public sealed class AutonomousExecutionInfo
{
    [JsonPropertyName("mode")]
    public string? Mode { get; set; }

    [JsonPropertyName("armingState")]
    public string? ArmingState { get; set; }

    [JsonPropertyName("selectedAccount")]
    public string? SelectedAccount { get; set; }

    [JsonPropertyName("selectedInstrument")]
    public string? SelectedInstrument { get; set; }

    [JsonPropertyName("quantity")]
    public int? Quantity { get; set; }

    [JsonPropertyName("frozenHashOk")]
    public bool? FrozenHashOk { get; set; }

    [JsonPropertyName("profileHash")]
    public string? ProfileHash { get; set; }

    [JsonPropertyName("configHash")]
    public string? ConfigHash { get; set; }

    [JsonPropertyName("bridgeHealth")]
    public string? BridgeHealth { get; set; }

    [JsonPropertyName("dataFreshness")]
    public string? DataFreshness { get; set; }

    [JsonPropertyName("positionState")]
    public string? PositionState { get; set; }

    [JsonPropertyName("workingEntry")]
    public string? WorkingEntry { get; set; }

    [JsonPropertyName("workingStop")]
    public string? WorkingStop { get; set; }

    [JsonPropertyName("workingTarget")]
    public string? WorkingTarget { get; set; }

    [JsonPropertyName("dailyPnl")]
    public decimal? DailyPnl { get; set; }

    [JsonPropertyName("remainingBotRisk")]
    public decimal? RemainingBotRisk { get; set; }

    [JsonPropertyName("completedTrades")]
    public int? CompletedTrades { get; set; }

    [JsonPropertyName("consecutiveLosses")]
    public int? ConsecutiveLosses { get; set; }

    [JsonPropertyName("cutoffCountdown")]
    public string? CutoffCountdown { get; set; }

    [JsonPropertyName("useSessionCutoff")]
    public bool? UseSessionCutoff { get; set; }

    [JsonPropertyName("cutoffOverrideEligible")]
    public bool? CutoffOverrideEligible { get; set; }

    [JsonPropertyName("cutoffOverrideActive")]
    public bool? CutoffOverrideActive { get; set; }

    [JsonPropertyName("lastCommandId")]
    public string? LastCommandId { get; set; }

    [JsonPropertyName("lastRejectionOrLockReason")]
    public string? LastRejectionOrLockReason { get; set; }

    [JsonPropertyName("featureEnabled")]
    public bool? FeatureEnabled { get; set; }

    [JsonPropertyName("allowedSimAccounts")]
    public List<string>? AllowedSimAccounts { get; set; }

    [JsonPropertyName("adapterKind")]
    public string? AdapterKind { get; set; }

    [JsonPropertyName("adapterLabel")]
    public string? AdapterLabel { get; set; }

    [JsonPropertyName("providerVerified")]
    public bool? ProviderVerified { get; set; }

    [JsonPropertyName("allowlisted")]
    public bool? Allowlisted { get; set; }

    [JsonPropertyName("reconciled")]
    public bool? Reconciled { get; set; }

    [JsonPropertyName("automationLocked")]
    public bool? AutomationLocked { get; set; }

    [JsonPropertyName("authoritativePosition")]
    public string? AuthoritativePosition { get; set; }

    [JsonPropertyName("bridgePerformance")]
    public BridgePerformanceInfo? BridgePerformance { get; set; }

    [JsonPropertyName("updatedAtUtc")]
    public DateTimeOffset? UpdatedAtUtc { get; set; }
}

public sealed class LiveDecisionInfo
{
    [JsonPropertyName("homeStatus")]
    public string? HomeStatus { get; set; }

    [JsonPropertyName("lifecycleStage")]
    public string? LifecycleStage { get; set; }

    [JsonPropertyName("isTodaysBest")]
    public bool IsTodaysBest { get; set; }

    [JsonPropertyName("currentMarketPrice")]
    public decimal? CurrentMarketPrice { get; set; }

    [JsonPropertyName("strengthReasons")]
    public List<string>? StrengthReasons { get; set; }

    [JsonPropertyName("warnings")]
    public List<string>? Warnings { get; set; }

    [JsonPropertyName("waitingMet")]
    public List<string>? WaitingMet { get; set; }

    [JsonPropertyName("waitingMissing")]
    public List<string>? WaitingMissing { get; set; }

    [JsonPropertyName("estimatedCompletion")]
    public string? EstimatedCompletion { get; set; }

    [JsonPropertyName("regimeLabel")]
    public string? RegimeLabel { get; set; }

    [JsonPropertyName("regimeExplanation")]
    public string? RegimeExplanation { get; set; }

    [JsonPropertyName("sessionLabel")]
    public string? SessionLabel { get; set; }

    [JsonPropertyName("sessionNote")]
    public string? SessionNote { get; set; }

    [JsonPropertyName("researchFeedback")]
    public string? ResearchFeedback { get; set; }

    [JsonPropertyName("executionExplanation")]
    public string? ExecutionExplanation { get; set; }

    [JsonPropertyName("expectedInvalidation")]
    public string? ExpectedInvalidation { get; set; }

    [JsonPropertyName("timeLimitNote")]
    public string? TimeLimitNote { get; set; }

    [JsonPropertyName("ageSeconds")]
    public int? AgeSeconds { get; set; }

    [JsonPropertyName("expiresAtUtc")]
    public DateTimeOffset? ExpiresAtUtc { get; set; }

    [JsonPropertyName("tradePlanDirection")]
    public string? TradePlanDirection { get; set; }

    [JsonPropertyName("tradePlanEntry")]
    public string? TradePlanEntry { get; set; }

    [JsonPropertyName("tradePlanStop")]
    public string? TradePlanStop { get; set; }

    [JsonPropertyName("tradePlanTarget1")]
    public string? TradePlanTarget1 { get; set; }

    [JsonPropertyName("tradePlanTarget2")]
    public string? TradePlanTarget2 { get; set; }

    [JsonPropertyName("tradePlanRisk")]
    public string? TradePlanRisk { get; set; }

    [JsonPropertyName("tradePlanRewardRisk")]
    public string? TradePlanRewardRisk { get; set; }

    [JsonPropertyName("whyNoTrade")]
    public string? WhyNoTrade { get; set; }

    [JsonPropertyName("edgeSuggestions")]
    public List<string>? EdgeSuggestions { get; set; }
}

public sealed class ResearchIntelligenceSummaryInfo
{
    [JsonPropertyName("recordedCandidates")]
    public int RecordedCandidates { get; set; }

    [JsonPropertyName("hypotheticalFills")]
    public int HypotheticalFills { get; set; }

    [JsonPropertyName("resolvedOutcomes")]
    public int ResolvedOutcomes { get; set; }

    [JsonPropertyName("ambiguousOutcomes")]
    public int AmbiguousOutcomes { get; set; }

    [JsonPropertyName("invalidRecords")]
    public int InvalidRecords { get; set; }

    [JsonPropertyName("dateRange")]
    public string? DateRange { get; set; }

    [JsonPropertyName("sampleStatus")]
    public string? SampleStatus { get; set; }

    [JsonPropertyName("disclaimer")]
    public string? Disclaimer { get; set; }

    [JsonPropertyName("patternSummaries")]
    public List<ResearchPatternSummaryInfo>? PatternSummaries { get; set; }
}

public sealed class ResearchPatternSummaryInfo
{
    [JsonPropertyName("patternId")]
    public string? PatternId { get; set; }

    [JsonPropertyName("direction")]
    public string? Direction { get; set; }

    [JsonPropertyName("candidates")]
    public int Candidates { get; set; }

    [JsonPropertyName("fills")]
    public int Fills { get; set; }

    [JsonPropertyName("averageR")]
    public double? AverageR { get; set; }

    [JsonPropertyName("medianR")]
    public double? MedianR { get; set; }

    [JsonPropertyName("target1Rate")]
    public double? Target1Rate { get; set; }

    [JsonPropertyName("stopRate")]
    public double? StopRate { get; set; }

    [JsonPropertyName("sampleStatus")]
    public string? SampleStatus { get; set; }
}

public sealed class OpportunityEligibilityInfo
{
    [JsonPropertyName("tradeableEligible")]
    public bool TradeableEligible { get; set; }

    [JsonPropertyName("requiredConditionsMet")]
    public int RequiredConditionsMet { get; set; }

    [JsonPropertyName("requiredConditionsTotal")]
    public int RequiredConditionsTotal { get; set; }

    [JsonPropertyName("setupProgressLabel")]
    public string? SetupProgressLabel { get; set; }

    [JsonPropertyName("blockingReasons")]
    public List<string>? BlockingReasons { get; set; }

    [JsonPropertyName("rejectionReasons")]
    public List<string>? RejectionReasons { get; set; }
}

public sealed class OpportunityScoreLineInfo
{
    [JsonPropertyName("category")]
    public string? Category { get; set; }

    [JsonPropertyName("earned")]
    public int Earned { get; set; }

    [JsonPropertyName("max")]
    public int Max { get; set; }
}

public sealed class OpportunityScoreInfo
{
    [JsonPropertyName("total")]
    public int Total { get; set; }

    [JsonPropertyName("maxTotal")]
    public int MaxTotal { get; set; } = 100;

    [JsonPropertyName("disclaimerText")]
    public string? DisclaimerText { get; set; }

    [JsonPropertyName("lines")]
    public List<OpportunityScoreLineInfo>? Lines { get; set; }
}

public sealed class OpportunityLevelsInfo
{
    [JsonPropertyName("triggerPrice")]
    public decimal? TriggerPrice { get; set; }

    [JsonPropertyName("entryZoneLow")]
    public decimal? EntryZoneLow { get; set; }

    [JsonPropertyName("entryZoneHigh")]
    public decimal? EntryZoneHigh { get; set; }

    [JsonPropertyName("stopReference")]
    public decimal? StopReference { get; set; }

    [JsonPropertyName("target1")]
    public decimal? Target1 { get; set; }

    [JsonPropertyName("target2")]
    public decimal? Target2 { get; set; }

    [JsonPropertyName("levelsStale")]
    public bool LevelsStale { get; set; }
}

public sealed class OpportunityRiskInfo
{
    [JsonPropertyName("riskPoints")]
    public decimal? RiskPoints { get; set; }

    [JsonPropertyName("rewardPointsT1")]
    public decimal? RewardPointsT1 { get; set; }

    [JsonPropertyName("rewardPointsT2")]
    public decimal? RewardPointsT2 { get; set; }

    [JsonPropertyName("rewardToRiskT1")]
    public decimal? RewardToRiskT1 { get; set; }

    [JsonPropertyName("rewardToRiskT2")]
    public decimal? RewardToRiskT2 { get; set; }

    [JsonPropertyName("riskPerMnq")]
    public decimal? RiskPerMnq { get; set; }

    [JsonPropertyName("riskPerNq")]
    public decimal? RiskPerNq { get; set; }

    [JsonPropertyName("suggestedMnqContracts")]
    public int? SuggestedMnqContracts { get; set; }

    [JsonPropertyName("suggestedNqContracts")]
    public int? SuggestedNqContracts { get; set; }

    [JsonPropertyName("contractSizingNote")]
    public string? ContractSizingNote { get; set; }

    [JsonPropertyName("notes")]
    public List<string>? Notes { get; set; }
}

public sealed class OpportunityConditionInfo
{
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("label")]
    public string? Label { get; set; }

    [JsonPropertyName("required")]
    public bool Required { get; set; }

    [JsonPropertyName("met")]
    public bool Met { get; set; }

    [JsonPropertyName("unavailable")]
    public bool Unavailable { get; set; }

    [JsonPropertyName("detail")]
    public string? Detail { get; set; }
}

public sealed class OpportunityCandidateInfo
{
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("patternId")]
    public string? PatternId { get; set; }

    [JsonPropertyName("patternName")]
    public string? PatternName { get; set; }

    [JsonPropertyName("patternVersion")]
    public string? PatternVersion { get; set; }

    [JsonPropertyName("direction")]
    public string? Direction { get; set; }

    [JsonPropertyName("status")]
    public string? Status { get; set; }

    [JsonPropertyName("score")]
    public OpportunityScoreInfo? Score { get; set; }

    [JsonPropertyName("levels")]
    public OpportunityLevelsInfo? Levels { get; set; }

    [JsonPropertyName("risk")]
    public OpportunityRiskInfo? Risk { get; set; }

    [JsonPropertyName("conditions")]
    public List<OpportunityConditionInfo>? Conditions { get; set; }

    [JsonPropertyName("completedConditions")]
    public List<string>? CompletedConditions { get; set; }

    [JsonPropertyName("missingConditions")]
    public List<string>? MissingConditions { get; set; }

    [JsonPropertyName("rejectionReasons")]
    public List<string>? RejectionReasons { get; set; }

    [JsonPropertyName("blockingReasons")]
    public List<string>? BlockingReasons { get; set; }

    [JsonPropertyName("explanation")]
    public string? Explanation { get; set; }

    [JsonPropertyName("primaryMissingReason")]
    public string? PrimaryMissingReason { get; set; }

    [JsonPropertyName("invalidationCondition")]
    public string? InvalidationCondition { get; set; }

    [JsonPropertyName("researchLabel")]
    public string? ResearchLabel { get; set; }

    [JsonPropertyName("dataFreshness")]
    public string? DataFreshness { get; set; }

    [JsonPropertyName("setupStartUtc")]
    public DateTimeOffset? SetupStartUtc { get; set; }

    [JsonPropertyName("lastEvaluatedUtc")]
    public DateTimeOffset? LastEvaluatedUtc { get; set; }

    [JsonPropertyName("sourceBarUtc")]
    public DateTimeOffset? SourceBarUtc { get; set; }

    [JsonPropertyName("configurationHash")]
    public string? ConfigurationHash { get; set; }

    [JsonPropertyName("timeline")]
    public List<string>? Timeline { get; set; }

    [JsonPropertyName("setupProgressLabel")]
    public string? SetupProgressLabel { get; set; }

    [JsonPropertyName("distanceFromPricePoints")]
    public decimal? DistanceFromPricePoints { get; set; }

    [JsonPropertyName("tradeableEligible")]
    public bool TradeableEligible { get; set; }

    [JsonPropertyName("eligibility")]
    public OpportunityEligibilityInfo? Eligibility { get; set; }

    [JsonPropertyName("strongestRejectionReason")]
    public string? StrongestRejectionReason { get; set; }

    [JsonPropertyName("sampleStatus")]
    public string? SampleStatus { get; set; }
}

public sealed class SeriesDiagnosticsInfo
{
    [JsonPropertyName("seriesKey")]
    public string? SeriesKey { get; set; }

    [JsonPropertyName("instrumentFullName")]
    public string? InstrumentFullName { get; set; }

    [JsonPropertyName("intervalType")]
    public string? IntervalType { get; set; }

    [JsonPropertyName("intervalValue")]
    public int? IntervalValue { get; set; }

    [JsonPropertyName("health")]
    public string? Health { get; set; }

    [JsonPropertyName("barsLoaded")]
    public int? BarsLoaded { get; set; }

    [JsonPropertyName("minimumBarsRequired")]
    public int? MinimumBarsRequired { get; set; }

    [JsonPropertyName("analyticsReady")]
    public bool? AnalyticsReady { get; set; }

    [JsonPropertyName("requestStartUtc")]
    public DateTimeOffset? RequestStartUtc { get; set; }

    [JsonPropertyName("requestCompletedUtc")]
    public DateTimeOffset? RequestCompletedUtc { get; set; }

    [JsonPropertyName("firstBarUtc")]
    public DateTimeOffset? FirstBarUtc { get; set; }

    [JsonPropertyName("latestCompletedBarUtc")]
    public DateTimeOffset? LatestCompletedBarUtc { get; set; }

    [JsonPropertyName("latestCompletedOpen")]
    public decimal? LatestCompletedOpen { get; set; }

    [JsonPropertyName("latestCompletedHigh")]
    public decimal? LatestCompletedHigh { get; set; }

    [JsonPropertyName("latestCompletedLow")]
    public decimal? LatestCompletedLow { get; set; }

    [JsonPropertyName("latestCompletedClose")]
    public decimal? LatestCompletedClose { get; set; }

    [JsonPropertyName("currentFormingStartUtc")]
    public DateTimeOffset? CurrentFormingStartUtc { get; set; }

    [JsonPropertyName("currentFormingEndUtc")]
    public DateTimeOffset? CurrentFormingEndUtc { get; set; }

    [JsonPropertyName("latestRealtimeUpdateUtc")]
    public DateTimeOffset? LatestRealtimeUpdateUtc { get; set; }

    [JsonPropertyName("lastBarsUpdateEventUtc")]
    public DateTimeOffset? LastBarsUpdateEventUtc { get; set; }

    [JsonPropertyName("barsUpdateEventCount")]
    public long? BarsUpdateEventCount { get; set; }

    [JsonPropertyName("updateHandlerAttached")]
    public bool? UpdateHandlerAttached { get; set; }

    [JsonPropertyName("requestAlive")]
    public bool? RequestAlive { get; set; }

    [JsonPropertyName("requestDisposed")]
    public bool? RequestDisposed { get; set; }

    [JsonPropertyName("staleThresholdMinutes")]
    public int? StaleThresholdMinutes { get; set; }

    [JsonPropertyName("seriesAgeMinutes")]
    public double? SeriesAgeMinutes { get; set; }

    [JsonPropertyName("effectiveMarketTimeUtc")]
    public DateTimeOffset? EffectiveMarketTimeUtc { get; set; }

    [JsonPropertyName("barsTimestampConvention")]
    public string? BarsTimestampConvention { get; set; }

    [JsonPropertyName("callbackErrorCode")]
    public string? CallbackErrorCode { get; set; }

    [JsonPropertyName("callbackErrorMessage")]
    public string? CallbackErrorMessage { get; set; }

    [JsonPropertyName("processingError")]
    public string? ProcessingError { get; set; }

    [JsonPropertyName("staleReason")]
    public string? StaleReason { get; set; }

    [JsonPropertyName("gapWarning")]
    public string? GapWarning { get; set; }
}

public sealed class DecisionInfo
{
    [JsonPropertyName("state")]
    public string State { get; set; } = "wait";

    [JsonPropertyName("headline")]
    public string Headline { get; set; } = string.Empty;

    [JsonPropertyName("explanation")]
    public string Explanation { get; set; } = string.Empty;

    [JsonPropertyName("whatToWaitFor")]
    public List<string> WhatToWaitFor { get; set; } = [];

    [JsonPropertyName("blockers")]
    public List<string> Blockers { get; set; } = [];
}

public sealed class RiskInfo
{
    [JsonPropertyName("accountName")]
    public string? AccountName { get; set; }

    [JsonPropertyName("accountProvider")]
    public string? AccountProvider { get; set; }

    [JsonPropertyName("accountStatus")]
    public string? AccountStatus { get; set; }

    [JsonPropertyName("position")]
    public string Position { get; set; } = "flat";

    [JsonPropertyName("quantity")]
    public int Quantity { get; set; }

    [JsonPropertyName("averagePrice")]
    public decimal? AveragePrice { get; set; }

    [JsonPropertyName("unrealizedPnl")]
    public decimal? UnrealizedPnl { get; set; }

    [JsonPropertyName("realizedPnl")]
    public decimal? RealizedPnl { get; set; }

    [JsonPropertyName("workingOrderCount")]
    public int? WorkingOrderCount { get; set; }

    [JsonPropertyName("latestExecution")]
    public string? LatestExecution { get; set; }

    [JsonPropertyName("bufferRemaining")]
    public decimal? BufferRemaining { get; set; }

    [JsonPropertyName("maximumPlannedRisk")]
    public decimal? MaximumPlannedRisk { get; set; }

    [JsonPropertyName("suggestedContracts")]
    public int? SuggestedContracts { get; set; }
}

public sealed class BridgeInfo
{
    [JsonPropertyName("configured")]
    public bool Configured { get; set; }

    [JsonPropertyName("running")]
    public bool Running { get; set; }

    [JsonPropertyName("dashboardConnected")]
    public bool DashboardConnected { get; set; }

    [JsonPropertyName("instrumentSubscribed")]
    public bool InstrumentSubscribed { get; set; }

    [JsonPropertyName("accountSubscribed")]
    public bool AccountSubscribed { get; set; }

    [JsonPropertyName("lastError")]
    public string? LastError { get; set; }
}

public sealed class HostToUiEnvelope
{
    [JsonPropertyName("kind")]
    public string Kind { get; set; } = "snapshot";

    [JsonPropertyName("payload")]
    public object? Payload { get; set; }

    [JsonPropertyName("effectiveConnectionState")]
    public string EffectiveConnectionState { get; set; } = "offline";

    [JsonPropertyName("dataAgeMs")]
    public long? DataAgeMs { get; set; }

    [JsonPropertyName("receivedAtUtc")]
    public DateTimeOffset ReceivedAtUtc { get; set; }

    [JsonPropertyName("staleThresholdMs")]
    public int StaleThresholdMs { get; set; } = ProtocolConstants.DefaultStaleThresholdMs;
}

public sealed class UiSettingsMessage
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = "settings";

    [JsonPropertyName("beginnerMode")]
    public bool? BeginnerMode { get; set; }

    [JsonPropertyName("staleThresholdMs")]
    public int? StaleThresholdMs { get; set; }

    [JsonPropertyName("selectedInstrument")]
    public string? SelectedInstrument { get; set; }

    [JsonPropertyName("confirmationInstrument")]
    public string? ConfirmationInstrument { get; set; }

    [JsonPropertyName("showTechnicalDetails")]
    public bool? ShowTechnicalDetails { get; set; }

    [JsonPropertyName("humanReviewedResearch")]
    public bool? HumanReviewedResearch { get; set; }

    [JsonPropertyName("evidenceGuidanceEnabled")]
    public bool? EvidenceGuidanceEnabled { get; set; }

    [JsonPropertyName("researchReportJson")]
    public string? ResearchReportJson { get; set; }

    [JsonPropertyName("newsCalendarCsv")]
    public string? NewsCalendarCsv { get; set; }

    [JsonPropertyName("riskProfileJson")]
    public string? RiskProfileJson { get; set; }

    [JsonPropertyName("tradingMode")]
    public string? TradingMode { get; set; }
}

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

    [JsonIgnore]
    public string? SeriesHealthPrimary1m => SeriesHealth?.M1;

    [JsonIgnore]
    public string? SeriesHealthPrimary5m => SeriesHealth?.M5;

    [JsonIgnore]
    public string? SeriesHealthPrimary15m => SeriesHealth?.M15;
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

    [JsonPropertyName("currentFormingStartUtc")]
    public DateTimeOffset? CurrentFormingStartUtc { get; set; }

    [JsonPropertyName("currentFormingEndUtc")]
    public DateTimeOffset? CurrentFormingEndUtc { get; set; }

    [JsonPropertyName("latestRealtimeUpdateUtc")]
    public DateTimeOffset? LatestRealtimeUpdateUtc { get; set; }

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
}

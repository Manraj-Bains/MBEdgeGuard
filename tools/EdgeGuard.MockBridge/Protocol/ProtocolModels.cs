using System.Text.Json.Serialization;

namespace EdgeGuard.MockBridge.Protocol;

public static class ProtocolConstants
{
    public const string PipeName = "MBEdgeGuard.Live.v1";
    public const int SchemaVersion = 1;
    public const int MaxMessageBytes = 65_536;
    public const decimal TickSize = 0.25m;
    public const int MaxSnapshotsPerSecond = 10;
}

public enum MockScenario
{
    Wait,
    Blocked,
    Ready,
    ContextLoading,
    TrendingUp,
    TrendingDown,
    Ranging,
    LowVolume,
    HighVolatility,
    NewsBlocked,
    RiskBlocked,
    CandidateObserved,
    ValidationDisabled,
    SetupEligibleDemo
}

public sealed class SnapshotMessage
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = ProtocolConstants.SchemaVersion;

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
}

public sealed class HeartbeatMessage
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = ProtocolConstants.SchemaVersion;

    [JsonPropertyName("type")]
    public string Type { get; set; } = "heartbeat";

    [JsonPropertyName("source")]
    public string Source { get; set; } = "mock";

    [JsonPropertyName("sequence")]
    public long Sequence { get; set; }

    [JsonPropertyName("sentAtUtc")]
    public DateTimeOffset SentAtUtc { get; set; }
}

public sealed class ConnectionInfo
{
    [JsonPropertyName("state")]
    public string State { get; set; } = "live";

    [JsonPropertyName("provider")]
    public string Provider { get; set; } = "MB EdgeGuard Mock Bridge";
}

public sealed class MarketInfo
{
    [JsonPropertyName("instrument")]
    public string Instrument { get; set; } = "MNQ DEMO";

    [JsonPropertyName("last")]
    public decimal Last { get; set; }

    [JsonPropertyName("bid")]
    public decimal Bid { get; set; }

    [JsonPropertyName("ask")]
    public decimal Ask { get; set; }

    [JsonPropertyName("sessionVolume")]
    public long SessionVolume { get; set; }

    [JsonPropertyName("direction")]
    public string Direction { get; set; } = "unclear";

    [JsonPropertyName("activity")]
    public string Activity { get; set; } = "normal";

    [JsonPropertyName("speed")]
    public string Speed { get; set; } = "normal";

    [JsonPropertyName("condition")]
    public string Condition { get; set; } = "ranging";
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

    [JsonPropertyName("position")]
    public string Position { get; set; } = "flat";

    [JsonPropertyName("quantity")]
    public int Quantity { get; set; }

    [JsonPropertyName("unrealizedPnl")]
    public decimal? UnrealizedPnl { get; set; }

    [JsonPropertyName("bufferRemaining")]
    public decimal? BufferRemaining { get; set; }

    [JsonPropertyName("maximumPlannedRisk")]
    public decimal? MaximumPlannedRisk { get; set; }

    [JsonPropertyName("suggestedContracts")]
    public int? SuggestedContracts { get; set; }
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

    [JsonPropertyName("confirmationInstrument")]
    public string? ConfirmationInstrument { get; set; }

    [JsonPropertyName("confirmationAgreement")]
    public string? ConfirmationAgreement { get; set; }

    [JsonPropertyName("stopDistancePoints")]
    public decimal? StopDistancePoints { get; set; }

    [JsonPropertyName("pointValue")]
    public decimal? PointValue { get; set; }
}

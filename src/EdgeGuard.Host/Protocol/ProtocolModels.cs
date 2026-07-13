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

    [JsonPropertyName("showTechnicalDetails")]
    public bool? ShowTechnicalDetails { get; set; }
}

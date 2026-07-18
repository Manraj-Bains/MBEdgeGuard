using System.Text.Json.Serialization;

namespace EdgeGuard.Host.Protocol;

/// <summary>Host → NinjaTrader execution command frame.</summary>
public sealed class ExecutionCommandMessage
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = ProtocolConstants.SchemaVersion;

    [JsonPropertyName("type")]
    public string Type { get; set; } = "execution.command.v1";

    [JsonPropertyName("source")]
    public string Source { get; set; } = "host";

    [JsonPropertyName("requestId")]
    public string RequestId { get; set; } = "";

    [JsonPropertyName("commandId")]
    public string? CommandId { get; set; }

    [JsonPropertyName("signalId")]
    public string? SignalId { get; set; }

    [JsonPropertyName("command")]
    public string Command { get; set; } = "";

    [JsonPropertyName("account")]
    public string? Account { get; set; }

    [JsonPropertyName("instrument")]
    public string? Instrument { get; set; }

    [JsonPropertyName("role")]
    public string? Role { get; set; }

    [JsonPropertyName("direction")]
    public string? Direction { get; set; }

    [JsonPropertyName("quantity")]
    public int Quantity { get; set; }

    [JsonPropertyName("limitPrice")]
    public double? LimitPrice { get; set; }

    [JsonPropertyName("stopPrice")]
    public double? StopPrice { get; set; }

    [JsonPropertyName("oco")]
    public string? Oco { get; set; }

    [JsonPropertyName("orderId")]
    public string? OrderId { get; set; }

    [JsonPropertyName("expiry")]
    public string? Expiry { get; set; }

    [JsonPropertyName("sentAtUtc")]
    public DateTimeOffset SentAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class BridgeExecutionEventMessage
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; }

    [JsonPropertyName("type")]
    public string Type { get; set; } = "";

    [JsonPropertyName("source")]
    public string? Source { get; set; }

    [JsonPropertyName("sequence")]
    public long Sequence { get; set; }

    [JsonPropertyName("sentAtUtc")]
    public DateTimeOffset SentAtUtc { get; set; }

    [JsonPropertyName("requestId")]
    public string? RequestId { get; set; }

    [JsonPropertyName("commandId")]
    public string? CommandId { get; set; }

    [JsonPropertyName("signalId")]
    public string? SignalId { get; set; }

    [JsonPropertyName("command")]
    public string? Command { get; set; }

    [JsonPropertyName("ok")]
    public bool? Ok { get; set; }

    [JsonPropertyName("code")]
    public string? Code { get; set; }

    [JsonPropertyName("detail")]
    public string? Detail { get; set; }

    [JsonPropertyName("orderId")]
    public string? OrderId { get; set; }

    [JsonPropertyName("account")]
    public string? Account { get; set; }

    [JsonPropertyName("instrument")]
    public string? Instrument { get; set; }

    [JsonPropertyName("provider")]
    public string? Provider { get; set; }

    [JsonPropertyName("providerVerified")]
    public bool? ProviderVerified { get; set; }

    [JsonPropertyName("allowlisted")]
    public bool? Allowlisted { get; set; }

    [JsonPropertyName("automationLocked")]
    public bool? AutomationLocked { get; set; }

    [JsonPropertyName("lockReason")]
    public string? LockReason { get; set; }

    [JsonPropertyName("role")]
    public string? Role { get; set; }

    [JsonPropertyName("state")]
    public string? State { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("quantity")]
    public int? Quantity { get; set; }

    [JsonPropertyName("filledQuantity")]
    public int? FilledQuantity { get; set; }

    [JsonPropertyName("limitPrice")]
    public double? LimitPrice { get; set; }

    [JsonPropertyName("stopPrice")]
    public double? StopPrice { get; set; }

    [JsonPropertyName("averageFillPrice")]
    public double? AverageFillPrice { get; set; }

    [JsonPropertyName("averagePrice")]
    public double? AveragePrice { get; set; }

    [JsonPropertyName("oco")]
    public string? Oco { get; set; }

    [JsonPropertyName("executionId")]
    public string? ExecutionId { get; set; }

    [JsonPropertyName("side")]
    public string? Side { get; set; }

    [JsonPropertyName("price")]
    public double? Price { get; set; }

    [JsonPropertyName("timeUtc")]
    public DateTimeOffset? TimeUtc { get; set; }

    [JsonPropertyName("endUtc")]
    public DateTimeOffset? EndUtc { get; set; }

    [JsonPropertyName("high")]
    public double? High { get; set; }

    [JsonPropertyName("low")]
    public double? Low { get; set; }

    [JsonPropertyName("close")]
    public double? Close { get; set; }

    [JsonPropertyName("health")]
    public string? Health { get; set; }

    [JsonPropertyName("degradeReason")]
    public string? DegradeReason { get; set; }

    [JsonPropertyName("criticalDepth")]
    public int? CriticalDepth { get; set; }

    [JsonPropertyName("replaceableDepth")]
    public int? ReplaceableDepth { get; set; }

    [JsonPropertyName("criticalCapacity")]
    public int? CriticalCapacity { get; set; }

    [JsonPropertyName("replaceableCapacity")]
    public int? ReplaceableCapacity { get; set; }

    [JsonPropertyName("criticalProduced")]
    public long? CriticalProduced { get; set; }

    [JsonPropertyName("criticalSent")]
    public long? CriticalSent { get; set; }

    [JsonPropertyName("criticalDropped")]
    public long? CriticalDropped { get; set; }

    [JsonPropertyName("replaceableProduced")]
    public long? ReplaceableProduced { get; set; }

    [JsonPropertyName("replaceableSent")]
    public long? ReplaceableSent { get; set; }

    [JsonPropertyName("replaceableCoalesced")]
    public long? ReplaceableCoalesced { get; set; }

    [JsonPropertyName("replaceableDropped")]
    public long? ReplaceableDropped { get; set; }

    [JsonPropertyName("callbackP95Ms")]
    public double? CallbackP95Ms { get; set; }

    [JsonPropertyName("writeP95Ms")]
    public double? WriteP95Ms { get; set; }

    [JsonPropertyName("managedMemoryBytes")]
    public long? ManagedMemoryBytes { get; set; }

    [JsonPropertyName("workerCount")]
    public int? WorkerCount { get; set; }

    [JsonPropertyName("activeSubscriptions")]
    public int? ActiveSubscriptions { get; set; }

    [JsonPropertyName("duplicateSubscriptionWarning")]
    public bool? DuplicateSubscriptionWarning { get; set; }
}

public sealed class BridgePerformanceInfo
{
    [JsonPropertyName("health")]
    public string? Health { get; set; }

    [JsonPropertyName("degradeReason")]
    public string? DegradeReason { get; set; }

    [JsonPropertyName("criticalDepth")]
    public int? CriticalDepth { get; set; }

    [JsonPropertyName("criticalCapacity")]
    public int? CriticalCapacity { get; set; }

    [JsonPropertyName("replaceableDepth")]
    public int? ReplaceableDepth { get; set; }

    [JsonPropertyName("replaceableCapacity")]
    public int? ReplaceableCapacity { get; set; }

    [JsonPropertyName("criticalProduced")]
    public long? CriticalProduced { get; set; }

    [JsonPropertyName("criticalSent")]
    public long? CriticalSent { get; set; }

    [JsonPropertyName("criticalDropped")]
    public long? CriticalDropped { get; set; }

    [JsonPropertyName("replaceableProduced")]
    public long? ReplaceableProduced { get; set; }

    [JsonPropertyName("replaceableSent")]
    public long? ReplaceableSent { get; set; }

    [JsonPropertyName("replaceableCoalesced")]
    public long? ReplaceableCoalesced { get; set; }

    [JsonPropertyName("replaceableDropped")]
    public long? ReplaceableDropped { get; set; }

    [JsonPropertyName("callbackP95Ms")]
    public double? CallbackP95Ms { get; set; }

    [JsonPropertyName("writeP95Ms")]
    public double? WriteP95Ms { get; set; }

    [JsonPropertyName("managedMemoryBytes")]
    public long? ManagedMemoryBytes { get; set; }

    [JsonPropertyName("workerCount")]
    public int? WorkerCount { get; set; }

    [JsonPropertyName("activeSubscriptions")]
    public int? ActiveSubscriptions { get; set; }

    [JsonPropertyName("duplicateSubscriptionWarning")]
    public bool? DuplicateSubscriptionWarning { get; set; }

    [JsonPropertyName("updatedAtUtc")]
    public DateTimeOffset? UpdatedAtUtc { get; set; }
}

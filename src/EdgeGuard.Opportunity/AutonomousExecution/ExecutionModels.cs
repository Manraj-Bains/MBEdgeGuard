using System.Text.Json.Serialization;
using EdgeGuard.Opportunity.FrozenLiveDebug;
using EdgeGuard.Opportunity.FrozenScalperOnly;

namespace EdgeGuard.Opportunity.AutonomousExecution;

public enum ExecutionMode
{
    Disabled = 0,
    SimOnly = 1
}

public enum ArmingState
{
    Disarmed = 0,
    ArmingChecks = 1,
    Armed = 2,
    Locked = 3,
    EmergencyStopped = 4
}

public enum OrderRole
{
    Entry = 0,
    Stop = 1,
    Target = 2,
    Flatten = 3
}

public enum OrderLifecycleState
{
    Working = 0,
    PartiallyFilled = 1,
    Filled = 2,
    Cancelled = 3,
    Rejected = 4
}

public enum PositionSide
{
    Flat = 0,
    Long = 1,
    Short = 2
}

/// <summary>Immutable frozen publication consumed by the execution subsystem.</summary>
public sealed class FrozenPublicationEvent
{
    public required string SignalId { get; init; }
    public required string CandidateId { get; init; }
    public required string Instrument { get; init; }
    public required string Direction { get; init; }
    public required DateTimeOffset SignalUtc { get; init; }
    public DateTimeOffset? SourceBarUtc { get; init; }
    public decimal? Entry { get; init; }
    public decimal? Stop { get; init; }
    public decimal? Target1 { get; init; }
    public decimal? Target2 { get; init; }
    public decimal? RiskPoints { get; init; }
    public string ProfileHash { get; init; } = FrozenLiveDebugConstants.FrozenProfileHash;
    public string ConfigHash { get; init; } = FrozenLiveDebugConstants.FrozenConfigHash;
    public string StrategyName { get; init; } = FrozenOnePositionLiveRecorder.StrategyName;
    public string SignalBook { get; init; } = FrozenOnePositionLiveRecorder.BookName;
}

public sealed class ExecutionCommand
{
    public required string CommandId { get; init; }
    public required string ExecutionKey { get; init; }
    public required string SignalId { get; init; }
    public required string Account { get; init; }
    public required string Instrument { get; init; }
    public required string Direction { get; init; }
    public required int Quantity { get; init; }
    public required decimal Entry { get; init; }
    public required decimal Stop { get; init; }
    public required decimal Target { get; init; }
    public decimal? RiskPoints { get; init; }
    public required string ConfigHash { get; init; }
    public required string ProfileHash { get; init; }
    public required DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset? SourceBarUtc { get; init; }
}

public sealed class AdapterOrder
{
    public required string OrderId { get; init; }
    public required string CommandId { get; init; }
    public required string SignalId { get; init; }
    public required OrderRole Role { get; init; }
    public required string Instrument { get; init; }
    public required string Account { get; init; }
    public required string Side { get; init; }
    public required int Quantity { get; init; }
    public int FilledQuantity { get; set; }
    public decimal? LimitPrice { get; init; }
    public decimal? StopPrice { get; init; }
    public required OrderLifecycleState State { get; set; }
    public string? OcoGroupId { get; init; }
    public string? RejectReason { get; set; }
    public DateTimeOffset UpdatedUtc { get; set; }
}

public sealed class AdapterExecution
{
    public required string ExecutionId { get; init; }
    public required string OrderId { get; init; }
    public required string CommandId { get; init; }
    public required string SignalId { get; init; }
    public required string Instrument { get; init; }
    public required string Account { get; init; }
    public required string Side { get; init; }
    public required int Quantity { get; init; }
    public required decimal Price { get; init; }
    public required DateTimeOffset TimeUtc { get; init; }
    public OrderRole Role { get; init; }
}

public sealed class AdapterPosition
{
    public required string Account { get; init; }
    public required string Instrument { get; init; }
    public required PositionSide Side { get; init; }
    public required int Quantity { get; init; }
    public decimal? AveragePrice { get; init; }
    public decimal? UnrealizedPnl { get; init; }
}

public sealed class AdapterAccountSnapshot
{
    public required string Account { get; init; }
    public required bool IsSimulation { get; init; }
    public required bool Connected { get; init; }
    public decimal? RealizedPnl { get; init; }
    public decimal? UnrealizedPnl { get; init; }
    public AdapterPosition Position { get; init; } = null!;
    public IReadOnlyList<AdapterOrder> WorkingOrders { get; init; } = [];
}

public sealed class ObservedExternalState
{
    public bool BridgeConnected { get; init; }
    public bool DataHealthy { get; init; }
    public string? BridgePipeHealth { get; init; }
    public bool ProviderVerified { get; init; }
    public bool Allowlisted { get; init; }
    public bool Reconciled { get; init; }
    public bool AutomationLocked { get; init; }
    public string? ObservedPosition { get; init; }
    public int? ObservedQuantity { get; init; }
    public int WorkingOrderCount { get; init; }
    public DateTimeOffset? EffectiveMarketTimeUtc { get; init; }
    public DateTimeOffset? LastPriceTimeUtc { get; init; }
    public decimal? Last { get; init; }
    public decimal? Bid { get; init; }
    public decimal? Ask { get; init; }
    public string? AccountName { get; init; }
    public TimeSpan? HostBridgeClockSkew { get; init; }
}

public sealed class BridgePerformanceSnapshot
{
    public string? Health { get; init; }
    public string? DegradeReason { get; init; }
    public int? CriticalDepth { get; init; }
    public int? CriticalCapacity { get; init; }
    public int? ReplaceableDepth { get; init; }
    public int? ReplaceableCapacity { get; init; }
    public long? CriticalProduced { get; init; }
    public long? CriticalSent { get; init; }
    public long? CriticalDropped { get; init; }
    public long? ReplaceableProduced { get; init; }
    public long? ReplaceableSent { get; init; }
    public long? ReplaceableCoalesced { get; init; }
    public long? ReplaceableDropped { get; init; }
    public double? CallbackP95Ms { get; init; }
    public double? WriteP95Ms { get; init; }
    public long? ManagedMemoryBytes { get; init; }
    public int? WorkerCount { get; init; }
    public int? ActiveSubscriptions { get; init; }
    public bool? DuplicateSubscriptionWarning { get; init; }
    public DateTimeOffset? UpdatedAtUtc { get; init; }
}

public sealed class BarQuote
{
    public required DateTimeOffset BarUtc { get; init; }
    public required decimal High { get; init; }
    public required decimal Low { get; init; }
    public required decimal Close { get; init; }
}

public sealed class AutonomousExecutionSnapshot
{
    public ExecutionMode Mode { get; init; }
    public ExecutionAdapterKind AdapterKind { get; init; }
    public string? AdapterLabel { get; init; }
    public ArmingState ArmingState { get; init; }
    public string? SelectedAccount { get; init; }
    public string? SelectedInstrument { get; init; }
    public int Quantity { get; init; }
    public bool FrozenHashOk { get; init; }
    public string ProfileHash { get; init; } = FrozenLiveDebugConstants.FrozenProfileHash;
    public string ConfigHash { get; init; } = FrozenLiveDebugConstants.FrozenConfigHash;
    public bool ProviderVerified { get; init; }
    public bool Allowlisted { get; init; }
    public bool Reconciled { get; init; }
    public bool AutomationLocked { get; init; }
    public string? AuthoritativePosition { get; init; }
    public BridgePerformanceSnapshot? BridgePerformance { get; init; }
    public string? BridgeHealth { get; init; }
    public string? DataFreshness { get; init; }
    public string? PositionState { get; init; }
    public string? WorkingEntry { get; init; }
    public string? WorkingStop { get; init; }
    public string? WorkingTarget { get; init; }
    public decimal DailyPnl { get; init; }
    public decimal RemainingBotRisk { get; init; }
    public int CompletedTrades { get; init; }
    public int ConsecutiveLosses { get; init; }
    public string? CutoffCountdown { get; init; }
    public bool UseSessionCutoff { get; init; } = true;
    public bool CutoffOverrideEligible { get; init; }
    public bool CutoffOverrideActive { get; init; }
    public string? LastCommandId { get; init; }
    public string? LastRejectionOrLockReason { get; init; }
    public bool FeatureEnabled { get; init; }
    public DateTimeOffset UpdatedUtc { get; init; }
}

public static class ExecutionKeyFactory
{
    public static string Create(FrozenPublicationEvent pub)
    {
        var material =
            $"{pub.StrategyName}|{pub.ConfigHash}|{pub.Instrument}|{pub.SignalUtc:o}|{pub.SourceBarUtc:o}|{pub.Direction}|{F(pub.Entry)}|{F(pub.Stop)}|{F(pub.Target1)}|{pub.SignalId}";
        var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(material));
        return Convert.ToHexString(hash)[..32].ToLowerInvariant();
    }

    public static string NewCommandId() =>
        "cmd-" + Guid.NewGuid().ToString("N")[..16];

    private static string F(decimal? v) =>
        v?.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture) ?? "null";
}

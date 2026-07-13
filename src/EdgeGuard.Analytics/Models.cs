namespace EdgeGuard.Analytics;

/// <summary>Immutable OHLCV bar used by deterministic analytics.</summary>
public sealed class OhlcvBar
{
    public DateTimeOffset StartUtc { get; init; }
    public DateTimeOffset EndUtc { get; init; }
    public decimal Open { get; init; }
    public decimal High { get; init; }
    public decimal Low { get; init; }
    public decimal Close { get; init; }
    public long Volume { get; init; }
    public bool IsComplete { get; init; } = true;
}

public enum SeriesHealth
{
    Loading,
    Healthy,
    Stale,
    Missing,
    Error
}

public enum MarketDirectionObservation
{
    Upward,
    Downward,
    Unclear,
    Unavailable
}

public enum MarketConditionObservation
{
    Trending,
    Ranging,
    Transitional,
    Unavailable
}

public enum MarketActivityObservation
{
    Quiet,
    Normal,
    VeryActive,
    Unavailable
}

public enum MarketSpeedObservation
{
    Slow,
    Normal,
    Fast,
    Unavailable
}

public enum SessionSegment
{
    Overnight,
    Premarket,
    Regular,
    Lunch,
    AfterHours,
    Closed,
    Unavailable
}

public enum NewsProtectionStatus
{
    Unavailable,
    Stale,
    Blocked,
    Clear
}

public enum ConfirmationAgreement
{
    Agrees,
    Disagrees,
    Mixed,
    Unavailable
}

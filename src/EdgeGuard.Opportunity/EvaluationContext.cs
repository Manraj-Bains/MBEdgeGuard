using EdgeGuard.Analytics;

namespace EdgeGuard.Opportunity;

/// <summary>Normalized inputs for deterministic pattern evaluation.</summary>
public sealed class OpportunityEvaluationContext
{
    public DateTimeOffset NowUtc { get; init; }
    public string Instrument { get; init; } = string.Empty;
    public bool BridgeConnected { get; init; }
    public bool PipeStale { get; init; }
    public bool GuidanceActivated { get; init; }
    public string ValidationStatus { get; init; } = "no-report";
    public int PriorObservationsForPattern { get; init; }
    /// <summary>Exact live-bound research profiles (may be empty).</summary>
    public IReadOnlyList<Research.PatternResearchProfile>? ResearchProfiles { get; init; }

    public decimal? Last { get; init; }
    public decimal? TickSize { get; init; } = FuturesPointValues.TickSizePoints;
    public decimal? PointValue { get; init; }

    public string? SeriesHealth1m { get; init; }
    public string? SeriesHealth5m { get; init; }
    public string? SeriesHealth15m { get; init; }
    public string? SeriesHealthConf1m { get; init; }
    public bool ContextReady { get; init; }

    public decimal? Vwap { get; init; }
    public decimal? Atr1 { get; init; }
    public decimal? Atr5 { get; init; }
    public decimal? Atr15 { get; init; }
    public decimal? TrendEfficiency15m { get; init; }
    public decimal? RelativeVolume { get; init; }
    public int? VwapCrossings { get; init; }

    public MarketDirectionObservation Direction1m { get; init; } = MarketDirectionObservation.Unavailable;
    public MarketDirectionObservation Direction5m { get; init; } = MarketDirectionObservation.Unavailable;
    public MarketDirectionObservation Direction15m { get; init; } = MarketDirectionObservation.Unavailable;
    public MarketActivityObservation Activity { get; init; } = MarketActivityObservation.Unavailable;
    public MarketConditionObservation Condition { get; init; } = MarketConditionObservation.Unavailable;
    public ConfirmationAgreement ConfirmationAgreement { get; init; } = ConfirmationAgreement.Unavailable;

    public decimal? RangeHigh5m { get; init; }
    public decimal? RangeLow5m { get; init; }
    public decimal? SwingHigh5m { get; init; }
    public decimal? SwingLow5m { get; init; }
    public decimal? LatestCompleted1mClose { get; init; }
    public decimal? LatestCompleted1mHigh { get; init; }
    public decimal? LatestCompleted1mLow { get; init; }
    public DateTimeOffset? LatestCompleted1mEndUtc { get; init; }
    public DateTimeOffset? CurrentForming1mEndUtc { get; init; }
    public DateTimeOffset? EffectiveMarketTimeUtc { get; init; }

    public NewsProtectionStatus NewsStatus { get; init; } = NewsProtectionStatus.Unavailable;
    public string? NewsExplanation { get; init; }

    public OpportunityEngineConfig Config { get; init; } = OpportunityEngineConfig.CreateDefaults();
    public TradingMode TradingMode { get; init; } = TradingMode.OpportunityEngine;
    public TradingModeConfig? ModeConfig { get; init; }
    public TradingModeState? ModeState { get; init; }
    /// <summary>
    /// Historical research evaluates deterministic market rules only.
    /// Live promotion / Research-Supported gates must not apply.
    /// </summary>
    public bool IsHistoricalResearch { get; init; }
    /// <summary>
    /// Host Frozen Scalper Only runtime — skips SelectiveScalperGate and unrelated ranking.
    /// Does not alter OpportunityEngineConfig / sealed hash.
    /// </summary>
    public bool FrozenScalperOnly { get; init; }
    public string? PreviousBestCandidateId { get; init; }
    public OpportunityStatus? PreviousBestStatus { get; init; }
    public int? PreviousBestScore { get; init; }
}

public static class OpportunityFeatures
{
    public static bool IsHealthy(string? health) =>
        string.Equals(health, "healthy", StringComparison.OrdinalIgnoreCase);

    public static bool IsStale(string? health) =>
        string.Equals(health, "stale", StringComparison.OrdinalIgnoreCase);

    public static bool PrimariesHealthy(OpportunityEvaluationContext ctx) =>
        IsHealthy(ctx.SeriesHealth1m) && IsHealthy(ctx.SeriesHealth5m) && IsHealthy(ctx.SeriesHealth15m);

    public static bool PrimariesStale(OpportunityEvaluationContext ctx) =>
        IsStale(ctx.SeriesHealth1m) || IsStale(ctx.SeriesHealth5m) || IsStale(ctx.SeriesHealth15m);

    public static bool HasFutureTimestamp(OpportunityEvaluationContext ctx)
    {
        var market = ctx.EffectiveMarketTimeUtc ?? ctx.NowUtc;
        if (ctx.LatestCompleted1mEndUtc is { } end && end > market.AddMinutes(1))
            return true;
        if (ctx.CurrentForming1mEndUtc is { } forming && forming > market.AddMinutes(ctx.Config.RangeLookbackBars))
            return true;
        return false;
    }

    /// <summary>
    /// Completed 1m confirmation uses latestCompleted1m OHLC only — never the forming candle.
    /// </summary>
    public static bool FormingWouldBeMisusedAsConfirmation(
        OpportunityEvaluationContext ctx,
        decimal trigger,
        OpportunityDirection direction)
    {
        // If we only have Last (L1) and no completed 1m close, we must not treat Last as confirmation.
        if (ctx.LatestCompleted1mClose is null)
            return ctx.Last is not null;
        return false;
    }

    public static decimal BufferPoints(OpportunityEvaluationContext ctx, int ticks) =>
        FuturesPointValues.TicksToPoints(ticks) > 0
            ? FuturesPointValues.TicksToPoints(ticks)
            : (ctx.TickSize ?? FuturesPointValues.TickSizePoints) * ticks;
}

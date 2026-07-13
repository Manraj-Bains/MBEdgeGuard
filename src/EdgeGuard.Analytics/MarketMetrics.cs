namespace EdgeGuard.Analytics;

public static class TrendEfficiency
{
    /// <summary>
    /// Efficiency = |net move| / sum(|bar-to-bar move|), bounded to [0,1].
    /// Null when insufficient history.
    /// </summary>
    public static decimal? Compute(IReadOnlyList<OhlcvBar> bars, int lookback)
    {
        if (lookback < 2 || bars.Count < lookback)
            return null;

        var slice = bars.Skip(bars.Count - lookback).ToList();
        var net = Math.Abs(slice[^1].Close - slice[0].Open);
        decimal path = 0m;
        for (var i = 1; i < slice.Count; i++)
            path += Math.Abs(slice[i].Close - slice[i - 1].Close);

        if (path <= 0m)
            return 0m;

        var value = net / path;
        if (value < 0m) return 0m;
        if (value > 1m) return 1m;
        return value;
    }
}

public static class RangeMetrics
{
    public sealed record Result(
        decimal High,
        decimal Low,
        decimal WidthPoints,
        decimal? WidthInAtr,
        decimal DistanceFromHigh,
        decimal DistanceFromLow);

    public static Result? Compute(IReadOnlyList<OhlcvBar> bars, int lookback, decimal? atr)
    {
        if (lookback < 1 || bars.Count < lookback)
            return null;

        var slice = bars.Skip(bars.Count - lookback).ToList();
        var high = slice.Max(b => b.High);
        var low = slice.Min(b => b.Low);
        var last = slice[^1].Close;
        var width = high - low;
        return new Result(
            high,
            low,
            width,
            atr is > 0 ? width / atr : null,
            high - last,
            last - low);
    }
}

public static class MarketObservations
{
    public static MarketDirectionObservation Direction(
        decimal? efficiency,
        decimal? netMove,
        decimal efficiencyTrendThreshold = 0.45m,
        decimal minMove = 0m)
    {
        if (efficiency is null || netMove is null)
            return MarketDirectionObservation.Unavailable;
        if (efficiency < efficiencyTrendThreshold || Math.Abs(netMove.Value) < minMove)
            return MarketDirectionObservation.Unclear;
        return netMove > 0
            ? MarketDirectionObservation.Upward
            : MarketDirectionObservation.Downward;
    }

    public static MarketConditionObservation Condition(
        decimal? efficiency,
        decimal? rangeWidthInAtr,
        int? vwapCrossings,
        bool higherTfAgrees,
        decimal trendingEfficiency = 0.55m,
        decimal rangingEfficiency = 0.30m,
        decimal rangingWidthAtr = 1.5m,
        int rangingCrossings = 3)
    {
        if (efficiency is null)
            return MarketConditionObservation.Unavailable;

        if (efficiency >= trendingEfficiency && higherTfAgrees)
            return MarketConditionObservation.Trending;

        if (efficiency <= rangingEfficiency &&
            rangeWidthInAtr is { } width && width <= rangingWidthAtr &&
            vwapCrossings is { } crossings && crossings >= rangingCrossings)
            return MarketConditionObservation.Ranging;

        return MarketConditionObservation.Transitional;
    }

    public static MarketSpeedObservation Speed(decimal? atrPercentile)
    {
        if (atrPercentile is null)
            return MarketSpeedObservation.Unavailable;
        if (atrPercentile < 0.33m) return MarketSpeedObservation.Slow;
        if (atrPercentile > 0.66m) return MarketSpeedObservation.Fast;
        return MarketSpeedObservation.Normal;
    }

    public static MarketActivityObservation Activity(decimal? relativeVolume)
    {
        if (relativeVolume is null)
            return MarketActivityObservation.Unavailable;
        if (relativeVolume < 0.7m) return MarketActivityObservation.Quiet;
        if (relativeVolume > 1.4m) return MarketActivityObservation.VeryActive;
        return MarketActivityObservation.Normal;
    }
}

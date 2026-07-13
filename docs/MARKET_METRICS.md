# Market metrics

Deterministic formulas live in `src/EdgeGuard.Analytics` (tested) and are mirrored for NinjaTrader in `ninjatrader/MBEdgeGuardAnalytics.cs`.

## Completed vs forming bars (critical)

NinjaTrader minute `Bars.GetTime(i)` / chart data-box timestamps use the **bar close (end)** time (`CloseTime` convention), not the open.

- Interval: `EndUtc = GetTime`, `StartUtc = EndUtc − period`
- A bar is **completed** only when `effectiveMarketTimeUtc >= EndUtc`
- At `08:18:41`, a 5m bar ending `08:20` and a 15m bar ending `08:30` are **forming**
- Latest completed 5m/15m ends at `08:15`
- Confirmed analytics, confirmation agreement, candidates, and research rows use **completed bars only**
- Forming OHLC is stored separately and labeled as intrabar / forming in diagnostics

Effective market time prefers Level 1 `marketDataTimeUtc`; wall-clock UTC is fallback only.

Analytics version for this semantics: `analytics-1.1.0`.

## Bar-based VWAP

`sum((H+L+C)/3 * V) / sum(V)` over completed bars in the configured session.

This is **bar-based VWAP**, not tick Order Flow VWAP.

## Wilder ATR

Period default 14. First value = simple average of true ranges; then Wilder smoothing. Completed bars only.

## Trend efficiency

`|net move| / sum(|close-to-close|)` over lookback, bounded to `[0,1]`. Null if insufficient history. Completed bars only.

## Relative volume

Compares current time-of-day bucket volume to the same bucket across prior sessions. Null until the configured baseline session count exists. Does not compare lunch directly to the open. Completed buckets only.

## Sessions

Default analysis timezone: `America/New_York`. Host machine local timezone is not used for market classification.

## Live vs Strategy Analyzer parity

- Live bridge: BarsRequest + CloseTime + `EndUtc <= effectiveMarketTime`
- Research strategy: `Calculate.OnBarClose` (completed chart bars only); realtime new entries refused
- Unavoidable difference: Analyzer uses the chart series under test; live uses multi-TF BarsRequest

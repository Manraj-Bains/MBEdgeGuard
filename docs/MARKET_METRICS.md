# Market metrics

Deterministic formulas live in `src/EdgeGuard.Analytics` (tested) and are mirrored for NinjaTrader in `ninjatrader/MBEdgeGuardAnalytics.cs`.

## Bar-based VWAP

`sum((H+L+C)/3 * V) / sum(V)` over completed bars in the configured session.

This is **bar-based VWAP**, not tick Order Flow VWAP.

## Wilder ATR

Period default 14. First value = simple average of true ranges; then Wilder smoothing.

## Trend efficiency

`|net move| / sum(|close-to-close|)` over lookback, bounded to `[0,1]`. Null if insufficient history.

## Relative volume

Compares current time-of-day bucket volume to the same bucket across prior sessions. Null until the configured baseline session count exists. Does not compare lunch directly to the open.

## Sessions

Default analysis timezone: `America/New_York`. Host machine local timezone is not used for market classification.

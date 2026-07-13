# Bars timestamp convention (NinjaTrader)

## Convention: CloseTime

For minute `BarsRequest` series, `Bars.GetTime(i)` returns the **close/end** timestamp
(same family of labels as the chart data box). It is **not** the bar open.

```
EndUtc   = NormalizeToUtc(GetTime(i))
StartUtc = EndUtc − periodMinutes
```

## Completion rule

```
completed  ⇔  effectiveMarketTimeUtc >= EndUtc
forming    ⇔  StartUtc <= effectiveMarketTimeUtc < EndUtc
```

Effective market time prefers Level 1 market-data time; wall-clock UTC is fallback.

## Bug that this fixes

Prior code assumed OpenTime and set `EndUtc = GetTime + period`.
A completed bar with GetTime `08:15` became `LatestCompleted = 08:20` (5m) or `08:30` (15m)
while those intervals were still active at `08:18:41`.

## Store layout

- `completedBars` — only bars with EndUtc ≤ effective market time
- `currentFormingBar` — separate slot; never used for confirmed analytics

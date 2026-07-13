# BarsRequest multi-timeframe repair

## Root cause (confirmed in source)

1. `EgBarSeriesBuffer` treated any completed-bar gap > 30 minutes as **permanent `Missing`**. Loading ~30 trading days of minute bars always includes overnight/weekend gaps, so primary 1/5/15 series never became `Healthy`, ATR/VWAP stayed null, and Overview stayed blank.
2. Confirmation agreement still ran on unhealthy confirmation buffers while primary direction was `unclear`, producing false **`disagree`**.
3. Host enrichment incorrectly treated “L1 bridge running” as healthy context, so the UI could show **CONTEXT ACTIVE** while series health was `Missing/Missing/Missing`.
4. Overview cards forced **Not calculated yet** for every `ninjatrader` source even when analytics later arrived.

## BarsRequest lifecycle

```
Start/Apply
  → resolve exact Instrument.GetInstrument(fullName)
  → Stop previous MultiTimeframeController (unsubscribe Update, Dispose)
  → create long-lived SeriesRequest fields (primary1m/5m/15m, confirmation1m/5m)
  → BarsRequest(instrument, fromLocal, toLocal)
  → BarsPeriod = Minute N
  → TradingHours = Default 24 x 7 (when available)
  → Update += OnBarsUpdate
  → Request(callback)   // constructor alone does NOT fetch bars
  → on NoError: copy completed bars (exclude last in-progress), MarkBootstrapComplete
  → real-time Update copies newly completed bars
  → GetSnapshotContext computes analytics when Healthy
  → ContextToJson → named pipe → Host merge → React
```

## Series states

| State | Meaning |
| --- | --- |
| notConfigured | Confirmation instrument not set |
| loading | Request in flight or insufficient bars for ATR floor |
| healthy | Bootstrap complete + enough completed bars |
| stale | Had healthy history; updates too old |
| missing | Instrument/data unavailable after request |
| error | BarsRequest or processing failure |
| stopped | Runtime stopped |

Gaps are diagnostics only (`gapWarning` / `GapCount`), not permanent Missing.

## Where errors appear

1. NinjaTrader **Output** tab: `[MBEdgeGuard] BarsRequest ...`
2. Bridge window **Refresh Status** (does not restart requests): per-series health + bars loaded + errors
3. Dashboard **Technical Details** (Advanced): series diagnostics + unavailable reasons

## Relative volume

May remain unavailable until enough same-time-of-day prior sessions exist. That must not suppress ATR, VWAP, direction, or condition.

## Confirmation

`agrees` / `disagrees` / `mixed` only when confirmation 1m is **healthy**. Otherwise `unavailable` with reason — never `disagree` while Missing.

## Manual NinjaTrader verification

1. Stop bridge and dashboard.
2. `npm run nt:copy-all`
3. Paste/replace in NinjaScript Editor in order: Models → Analytics → MultiTimeframe → Bridge → ResearchStrategy
4. Compile F5; restart NinjaTrader if needed.
5. Open MB EdgeGuard Bridge; set exact primary + confirmation full names; select Sim101; Start/Apply.
6. Watch Status: series should move `loading → healthy` with rising `bars=`.
7. `npm run dev` — ATR/VWAP/direction should populate; confirmation must not say disagree while loading/missing.
8. Never enable the research strategy on a live chart/account.

**Repository verification is not NinjaTrader runtime verification.**

## Troubleshooting: Series health remains Missing

- Exact instrument / confirmation full names (no silent substitution)
- Data provider historical access / Tools → Historical Data
- TradingHours template (`Default 24 x 7`)
- NinjaTrader Output BarsRequest errors
- Status window `bars=` counts
- After recompile: Stop, then Start/Apply again (no duplicate subscriptions)

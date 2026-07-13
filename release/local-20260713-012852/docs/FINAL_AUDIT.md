# Final software audit — MB EdgeGuard

Date: 2026-07-13  
Scope: completed-vs-forming bar correctness pass + repository completion audit.

## Critical issue (fixed)

| Issue | Severity | Resolution |
| --- | --- | --- |
| Latest completed 5m/15m showed future close labels (e.g. 08:20 / 08:30 at 08:18:41) | Critical | NinjaTrader `GetTime` is **CloseTime**; code treated it as open and added period. Fixed with `EgBarIntervalSemantics` + `EndUtc <= effectiveMarketTime` + separate `CurrentFormingBar`. |
| Confirmed analytics could include forming interval EndUtc | Critical | Completed store rejects EndUtc &gt; effective market time; analytics use `Buffer.Bars` (completed only). |
| Count-1 alone insufficient as completion rule | High | Replaced with time-based completion; last bar always re-synced for forming OHLC. |

## Other findings

| Issue | Severity | Resolution |
| --- | --- | --- |
| Forming timestamps not on wire/UI | Medium | Added `currentFormingStartUtc` / `currentFormingEndUtc`, effective market time, convention, analytics version on context/series. |
| No manual metric validation UI | Medium | Added Research → Metric Validation with local persistence + JSON export. |
| Analytics version still 1.0.0 after semantic change | Medium | Bumped to `analytics-1.1.0`. |
| Research strategy / live parity undocumented | Medium | Documented in MARKET_METRICS.md and strategy comments (`OnBarClose` vs BarsRequest). |
| Mock bridge still emits analytics-1.0.0 | Low | Intentionally deferred cosmetic; mock remains DEMO-labelled. |
| Research recorder full HTF as-of attachment | Low | Deferred: no production recorder rows invent HTF futures; strengthen when recorder path expands. |
| Direct NT install automation | N/A | Intentionally deferred / forbidden — copy-to-clipboard only. |

## Intentionally deferred

- Automatic Strategy Analyzer execution
- Claiming NinjaTrader runtime repair without manual compile/run
- Real SETUP ELIGIBLE without human-reviewed activation
- Any order submit/modify/cancel/flatten
- Profitability claims
- Cloud upload of validation/research artifacts

## Manual verification still required

1. Compile NT files in documented order and run live MNQ L1 + multi-TF.
2. At a known wall/market time, confirm latest completed 5m/15m ≤ effective market time and forming ends are the active intervals.
3. Compare ATR/VWAP/direction to NT charts via Metric Validation (manual).
4. Run Strategy Analyzer research per FINAL_RESEARCH_STEPS.md.

## Safety gates preserved

- Live bridge remains read-only (static forbidden-method tests).
- Research strategy retains State.Realtime entry guard.
- Evidence guidance requires explicit human activation.
